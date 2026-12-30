using WinXotic.Beacn;
using View = WinXotic.Beacn.View;
namespace GHelper;
public partial class SettingsForm
{
    static void PanelTest(View start)
    {
        using var usb=Usb.Open();
        using var log=new StreamWriter("panel-test.txt",false){AutoFlush=true};
        log.WriteLine(usb.Description);
        using var c=new Controller();
        var p=new Protocol(usb.Write,usb.Read,c.Turn,c.Button);
        try{
            p.Start();log.WriteLine("Firmware "+p.Firmware+" polling "+p.Polling);
            Slot[][] pages=[start.Slots,[new("Browser",45,30,true,false,0xffe164),new("Game",78,61,true,false,0x749eff),new("Aux 1",55,42,false,false,0xff7733),new("Aux 2",35,35,false,false,0xfe74bd)]];
            var view=start;View? last=null;
            long until=Environment.TickCount64+120000;
            while(Environment.TickCount64<until&&!File.Exists("end-test.flag")){
                p.Tick();
                c.Drain(i=>{
                    log.WriteLine(i);
                    if(i.Key=="mix")view=view with{Audience=!view.Audience};
                    if(i.Key is "left" or "right"){pages[view.Page]=view.Slots;int page=i.Key=="left"?0:1;view=view with{Page=page,Slots=pages[page]};}
                    if(i.Key is "mute" or "turn" or "dial"){
                        var values=view.Slots.ToArray();var s=values[i.Index];
                        values[i.Index]=i.Key switch{
                            "mute"=>s with{Muted=!s.Muted},
                            "dial"=>s with{Linked=!s.Linked},
                            _=>s with{Personal=Math.Clamp(s.Personal+(s.Linked||!view.Audience?i.Value:0),0,100),Audience=Math.Clamp(s.Audience+(s.Linked||view.Audience?i.Value:0),0,100)}
                        };
                        view=view with{Slots=values};
                    }
                });
                Controller.Draw(last,view,p.Draw);
                p.Lights(last,view);
                if(last?.Page!=view.Page)log.WriteLine("LEDs and page "+view.Page+" "+view.Slots[0].Name);
                if(last==null)log.WriteLine("Full frame sent");
                last=view;Thread.Sleep(18);
            }
        }finally{p.Stop();log.WriteLine("Released");}
    }
}
