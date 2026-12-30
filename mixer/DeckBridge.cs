using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GHelper;

internal sealed class DeckBridge : IDisposable
{
    private readonly TcpListener listener=new(IPAddress.Loopback,0){ExclusiveAddressUse=true};
    private readonly CancellationTokenSource shutdown=new();
    private readonly Func<string,int,CancellationToken,Task<bool>> send;
    private readonly Queue<long> recent=new();
    private readonly string host;
    internal string Url=>"ws://"+host+"/mixer";
    internal string Authorization {get;}="Bearer "+Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private int stopped;

    internal DeckBridge(Func<string,int,CancellationToken,Task<bool>> send)
    {
        this.send=send;
        listener.Start(2);
        host=listener.LocalEndpoint.ToString()!;
        _=Task.Run(Serve);
    }

    // Just one client. Keep port authorization and command ordering session-local.
    private async Task Serve()
    {
        var token=shutdown.Token;
        try
        {
            while(!token.IsCancellationRequested)
            {
                try
                {
                    using var peer=await listener.AcceptTcpClientAsync(token);
                    if(peer.Client.RemoteEndPoint is IPEndPoint ip && IPAddress.IsLoopback(ip.Address))
                    {
                        peer.NoDelay=true;
                        using var stream=peer.GetStream();
                        if(await Upgrade(stream,token))
                        {
                            using var socket=WebSocket.CreateFromStream(stream,true,null,TimeSpan.FromSeconds(30));
                            await Commands(socket,token);
                        }
                    }
                }
                catch(Exception) when(!token.IsCancellationRequested){ /* Disconnect failed peers. */ }
                await Task.Delay(125,token);
            }
        }
        catch(Exception) when(token.IsCancellationRequested){}
        finally{shutdown.Dispose();}
    }

    // Minimal HTTP/1.1 upgrade on a private loopback socket. No HTTP.sys
    // reservation, wildcard bindings, origin-bearing requests or URL tokens.
    private async Task<bool> Upgrade(NetworkStream stream,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var data=new byte[4096];
        int count=0;
        while(count<data.Length)
        {
            int read=await stream.ReadAsync(data.AsMemory(count),deadline.Token);
            if(read==0)return false;
            count+=read;
            if(data.AsSpan(0,count).EndsWith("\r\n\r\n"u8))break;
        }
        if(!data.AsSpan(0,count).EndsWith("\r\n\r\n"u8))return false;
        var lines=Encoding.ASCII.GetString(data,0,count-4).Split("\r\n");
        if(lines[0]!="GET /mixer HTTP/1.1")return false;
        var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in lines.Skip(1))
        {
            int colon=line.IndexOf(':');
            if(colon<=0 || line.Any(char.IsControl) ||
                line[..colon].Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='-') ||
                !headers.TryAdd(line[..colon],line[(colon+1)..].Trim()))return false;
        }
        if(headers.ContainsKey("Origin") || headers.ContainsKey("Transfer-Encoding") ||
           headers.ContainsKey("Content-Length") || headers.GetValueOrDefault("Host")!=host ||
           !string.Equals(headers.GetValueOrDefault("Upgrade"),"websocket",StringComparison.OrdinalIgnoreCase) ||
           !string.Equals(headers.GetValueOrDefault("Connection"),"Upgrade",StringComparison.OrdinalIgnoreCase) ||
           headers.GetValueOrDefault("Sec-WebSocket-Version")!="13" ||
           !headers.TryGetValue("Authorization",out var auth) ||
           !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(auth),Encoding.ASCII.GetBytes(Authorization)) ||
           !headers.TryGetValue("Sec-WebSocket-Key",out var key) || key.Length!=24 ||
           !Convert.TryFromBase64String(key,new byte[16],out var size) || size!=16)return false;
        // Protocol-required RFC 6455 handshake. Authentication used the bearer header above.
        string accept=Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key+"258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var response="HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: "+accept+"\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response),deadline.Token);
        return true;
    }

    private async Task Commands(WebSocket socket,CancellationToken token)
    {
        var payload=new byte[256];
        while(socket.State==WebSocketState.Open && !token.IsCancellationRequested)
        {
            var message=await socket.ReceiveAsync(payload.AsMemory(),token);
            if(message.MessageType==WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,null,token);
                return;
            }
            if(!message.EndOfMessage || message.MessageType!=WebSocketMessageType.Text)return;
            long now=Environment.TickCount64;
            while(recent.TryPeek(out var last) && now-last>=1000)recent.Dequeue();
            if(recent.Count>=40)return;
            recent.Enqueue(now);
            using var json=JsonDocument.Parse(payload.AsMemory(0,message.Count),new JsonDocumentOptions{MaxDepth=1});
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return;
            string? command=null;
            int? value=null;
            foreach(var field in json.RootElement.EnumerateObject())
            {
                if(field.Name=="command" && command==null && field.Value.ValueKind==JsonValueKind.String)
                    command=field.Value.GetString();
                else if(field.Name=="value" && value==null && field.Value.TryGetInt32(out int step))
                    value=step;
                else return;
            }
            bool allowed=command switch
            {
                "page" or "channel"=>value is -1 or 1,
                "gain" or "master" or "audience"=>value is >=-5 and <=5 and not 0,
                "channelmute" or "mute" or "submix"=>value is null or 0,
                _=>false
            };
            if(!allowed)return;
            bool dispatched=await send(command!,value??0,token);
            await socket.SendAsync(Encoding.UTF8.GetBytes(dispatched?"{\"ok\":true}":"{\"ok\":false}"),
                WebSocketMessageType.Text,true,token);
        }
    }

    public void Dispose()
    {
        if(Interlocked.Exchange(ref stopped,1)!=0)return;
        shutdown.Cancel();
        listener.Stop();
    }
}
