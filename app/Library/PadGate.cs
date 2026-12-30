namespace GHelper.Library;

internal sealed class PadGate
{
    // Release each button, trigger and stick independently. A drifting stick or
    // latched trigger must never swallow unrelated gameplay after closing the Hub.
    private ushort buttons=ushort.MaxValue;
    private bool leftTrigger=true,rightTrigger=true,leftStick=true,rightStick=true;
    internal bool WaitingForNeutral=>buttons!=0 || leftTrigger || rightTrigger || leftStick || rightStick;
    private static bool Centered(short x,short y,int limit)=>Math.Abs((int)x)<limit && Math.Abs((int)y)<limit;
    internal static bool Neutral(LibraryGamepad.State state)=>state.Buttons==0 &&
        state.LeftTrigger<=30 && state.RightTrigger<=30 &&
        Centered(state.LeftX,state.LeftY,7849) && Centered(state.RightX,state.RightY,8689);
    internal LibraryGamepad.State Route(LibraryGamepad.State state, bool menu)
    {
        if(menu)
        {
            buttons=ushort.MaxValue;
            leftTrigger=rightTrigger=leftStick=rightStick=true;
            return default;
        }
        if(!WaitingForNeutral)return state;
        buttons&=state.Buttons;
        leftTrigger&=state.LeftTrigger>30;
        rightTrigger&=state.RightTrigger>30;
        leftStick&=!Centered(state.LeftX,state.LeftY,7849);
        rightStick&=!Centered(state.RightX,state.RightY,8689);
        if(!WaitingForNeutral)return state;
        state.Buttons=(ushort)(state.Buttons&~buttons);
        if(leftTrigger)state.LeftTrigger=0;
        if(rightTrigger)state.RightTrigger=0;
        if(leftStick)state.LeftX=state.LeftY=0;
        if(rightStick)state.RightX=state.RightY=0;
        // Avoid repeated neutral submissions while only held controls are moving.
        return Neutral(state)?default:state;
    }
}
