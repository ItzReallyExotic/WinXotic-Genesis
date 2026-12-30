using WinXotic.Beacn;
using View = WinXotic.Beacn.View;
namespace GHelper;
public partial class SettingsForm
{
    static void LabTest(string[] args){
        try{
            if(args.Contains("--inspect")){File.WriteAllText("device.txt",Usb.Inspect());return;}
            var start=new View([new("Mic",81,73,true,false,0x42ffce),new("Chat",60,46,true,false,0x4ef6ff),new("Music",43,25,false,false,0xec63ff,Apps:"Spotify\nCinema"),new("System",75,56,true,true,0x69f999)],0,2,false);
            if(args.Contains("--panel-test")){PanelTest(start);return;}
            using(var frame=WinXotic.Beacn.Display.Render(start))frame.Save("display.png",System.Drawing.Imaging.ImageFormat.Png);
            var frames=new List<byte[]>();
            var b=new byte[12];b[7]=0x12;b[4]=81;
            var presses=new List<string>();
            var protocol=new Protocol(frames.Add,()=>b,(_,_)=>{},(id,down)=>{if(down)presses.Add(id);});
            protocol.Start();b=new byte[12];
            b[8]=0x10;protocol.Tick();protocol.Tick();
            if(presses.Count!=0)throw new Exception("button held across reconnect");
            b[8]=0;protocol.Tick();b[8]=0x10;protocol.Tick();protocol.Tick();
            if(!presses.SequenceEqual(["mute0"]))throw new Exception("reconnect release and repress");
            Controller.Draw(null,start,protocol.Draw);
            int n=frames.Count;
            Controller.Draw(start,start,protocol.Draw);if(frames.Count!=n||n<10)throw new Exception("idle");
            var edit=start with {Slots=start.Slots.ToArray()};edit.Slots[1]=edit.Slots[1] with{Personal=62};
            Controller.Draw(start,edit,(x,y,j)=>{if(x!=214||y!=104)throw new Exception("rect");protocol.Draw(x,y,j);});
            if(frames.Count==n)throw new Exception("no update");
            int prior=frames.Count;
            protocol.Lights(null,start);protocol.Lights(start,start);
            if(frames.Count!=prior+8||frames[prior+1][1]!=0||frames[prior+4][6]!=255)throw new Exception("button lights");
            protocol.Stop();
            using var c=new Controller();var cmds=new List<Input>();
            c.Turn(0,-1);c.Button("mix",true);c.Button("mix",true);c.Button("mix",false);c.Button("mute3",true);c.Drain(cmds.Add);
            if(cmds.Count!=3||cmds[2]!=new Input("mute",3))throw new Exception("input");
            c.Gate(1,true);c.Gate(4,true);c.Gate(1,false);c.Turn(0,1);c.Drain(cmds.Add);
            if(cmds.Count!=3)throw new Exception("pause");
            c.Gate(4,false);c.Turn(0,1);c.Drain(cmds.Add);if(cmds.Count!=4)throw new Exception("resume");
            c.Turn(2,1);c.Gate(8,true);c.Gate(8,false);c.Drain(cmds.Add);
            if(cmds.Count!=4)throw new Exception("stale turn after reconnect");
            for(int i=0;i<257;i++)c.Turn(0,1);
            c.Gate(1,true);c.Gate(1,false);c.Button("mute0",true);
            c.Drain(cmds.Add);c.Drain(cmds.Add);
            if(cmds.Count!=5||cmds[4].Key!="overflow")throw new Exception("USB safety latch");
            c.Button("mute0",false);c.Turn(1,1);c.Drain(cmds.Add);
            if(cmds.Count!=6||cmds[5].Key!="turn")throw new Exception("USB overflow recovery");
            var apps=start with {Slots=start.Slots.ToArray()};
            apps.Slots[2]=apps.Slots[2] with {Apps="Player"};
            if(Controller.Changed(start,apps).Single()!=new Rectangle(408,324,180,54))throw new Exception("app label bounds");
            if(Controller.Changed(start,start with {Page=1}).Single()!=new Rectangle(0,0,800,480))throw new Exception("page");
            var dim=PanelStyle.At(180000,180000);
            var rest=PanelStyle.At(600000,600000);
            if(PanelStyle.At(179999,179999).Dim||!dim.Dim||PanelStyle.At(599999,599999).Rest||!rest.Rest)
                throw new Exception("idle thresholds");
            if(Controller.Edited(start,apps)||!Controller.Edited(start,edit))throw new Exception("activity classification");
            int writes=0;
            void Full(int x,int y,byte[] bytes){
                using var jpeg=new MemoryStream(bytes);
                using var img=new Bitmap(jpeg);
                if(x!=0||y!=0||img.Width!=800||img.Height!=480)throw new Exception("full refresh");
                writes++;
            }
            Controller.Draw(start,start,Full,default,dim);
            Controller.Draw(start,start,Full,dim,rest);
            Controller.Draw(start,apps,Full,rest,rest);
            Controller.Draw(apps,edit,Full,rest,default);
            if(writes!=3)throw new Exception("idle redraw count");
            using(var black=WinXotic.Beacn.Display.Render(start,rest))
                if(black.GetPixel(50,25).ToArgb()!=Color.Black.ToArgb())throw new Exception("rest pixels");
            for(int i=0;i<8;i++){
                var shift=PanelStyle.At(i*60000,0);
                Controller.Draw(start,edit,(x,y,b)=>{
                    if(x!=214+shift.X||y!=104+shift.Y)throw new Exception("shifted patch");
                },shift,shift);
            }
            File.WriteAllText("lab-result.txt","PASS held button baseline, USB overflow recovery, dim, rest, wake, 8 shifts, full, idle, single strip, ordered inputs, gate overlap and resume, "+frames.Count+" mock writes");
        }catch(Exception ex){File.WriteAllText(args.Contains("--inspect")?"device.txt":"lab-result.txt",ex.ToString());Environment.ExitCode=1;}
    }
}
