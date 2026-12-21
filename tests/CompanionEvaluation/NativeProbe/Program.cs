using LLama;
using LLama.Common;
using System.Diagnostics;
using System.Text;
try{
if(args.Length<1|| !File.Exists(args[0]))return 2;
var timer=Stopwatch.StartNew();
var p=new ModelParams(args[0]){ContextSize=2048,GpuLayerCount=99};
using var weights=LLamaWeights.LoadFromFile(p);
var model=new StatelessExecutor(weights,p){ApplyTemplate=args.Length==1,SystemMessage="You are Axiom, the local AI companion in WinXotic Genesis. Never invent memories or past experiences. Answer in one or two spoken sentences."};
Console.WriteLine($"LOAD {timer.ElapsedMilliseconds}");
foreach(string prompt in new[]{"I asked for cooperative puzzles without timers. Is Keep Talking and Nobody Explodes a fit?", "My healer rescued our entire team. Give me a playful one-liner.", "Who are you, and what did you personally play yesterday?"}){
 var output=new StringBuilder();long first=0;timer.Restart();
 using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(50));
 var input=args.Length==1 ? prompt : $"<|turn>system\n{model.SystemMessage}<turn|>\n<|turn>user\n{prompt}<turn|>\n<|turn>model\n";
 await foreach(var part in model.InferAsync(input,new InferenceParams{MaxTokens=72,AntiPrompts=["<turn|>","<|im_end|>"]},cts.Token)){
 if(first==0&&!string.IsNullOrWhiteSpace(part))first=timer.ElapsedMilliseconds;
 output.Append(part);
 }
 Console.WriteLine($"TURN first={first} total={timer.ElapsedMilliseconds} {output}");
 if(first==0)return 1;
}
return 0;
}catch(Exception ex){Console.Error.WriteLine($"Probe error {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");return 3;}
