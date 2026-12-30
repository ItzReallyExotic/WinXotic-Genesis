using System.Runtime.InteropServices;

namespace GHelper.Library;

internal static class LibraryGamepad
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);

    internal const ushort Back = 0x2000;
    private static readonly Router Pads = new();

    internal static ushort StickDirection(short x, short y, ref int axis)
    {
        const int enter = 20000, release = 14000;
        int horizontal = Math.Abs((int)x);
        int vertical = Math.Abs((int)y);
        // A direct quarter-turn need not cross the radial dead zone.
        if ((axis == 1 && horizontal < release) || (axis == 2 && vertical < release)) axis = 0;
        if (vertical >= enter && vertical - horizontal >= 6500) axis = 2;
        else if (horizontal >= enter && horizontal - vertical >= 6500) axis = 1;
        if (axis == 0 && Math.Max(horizontal, vertical) >= enter)
            axis = horizontal >= vertical ? 1 : 2;
        return axis switch
        {
            1 when horizontal >= release => (ushort)(x < 0 ? 4 : 8),
            2 when vertical >= release => (ushort)(y < 0 ? 2 : 1),
            _ => 0
        };
    }

    // The HUD, console and editor poll at different rates. Route a held B press only once.
    internal static bool TryBack(ushort input) => Pads.TryBack(input);
    internal static ushort Read() => Pads.Read(Environment.TickCount64, Poll);

    internal static int Preferred = -1;
    internal static State? Live(int slot) => XInputGetState((uint)slot, out var reading) == 0 ? reading : null;

    private static Sample? Poll(int index) =>
        (Preferred < 0 || Preferred == index || Live(Preferred) == null) &&
        XInputGetState((uint)index, out var state) == 0 ? new Sample(state.Buttons, state.LeftX, state.LeftY) : null;

    internal readonly record struct Sample(ushort Buttons, short X = 0, short Y = 0);

    internal sealed class Router
    {
        private const int Count = 4;
        private readonly int[] axis = new int[Count];
        private readonly bool[] neutralRequired = new bool[Count];
        private readonly long[] retry = new long[Count];
        private readonly int[] contacts = new int[Count];
        private readonly ushort[] previous = new ushort[Count];
        private int active = -1;
        private bool backConsumed;

        internal bool TryBack(ushort input)
        {
            if ((input & Back) == 0 || backConsumed) return false;
            backConsumed = true;
            return true;
        }

        // Never combine buttons across players. A held input on an inactive pad must
        // return to neutral before it can take over from the active controller.
        internal ushort Read(long now, Func<int,Sample?> poll)
        {
            int candidate = -1;
            bool ownerHeld = active >= 0 && previous[active] != 0;
            for (int i = 0; i < Count; i++)
            {
                if (now < retry[i]) continue;
                if (poll(i) is not { } sample)
                {
                    retry[i] = now + 500;
                    neutralRequired[i] = true;
                    axis[i] = 0;
                    previous[i] = 0;
                    continue;
                }
                ushort buttons = sample.Buttons;
                ushort analog = StickDirection(sample.X, sample.Y, ref axis[i]);
                int pad = buttons & 15;
                if (pad == 0) buttons |= analog;
                else if ((pad & (pad - 1)) != 0)
                {
                    // Resolve overlapping D-pad contacts to one edge, preserving the last held direction.
                    int fresh = pad & ~contacts[i];
                    int chosen = (pad & 3) == 3 || (pad & 12) == 12 ? 0 :
                        fresh is 1 or 2 or 4 or 8 ? fresh :
                        (previous[i] & pad) != 0 ? previous[i] & pad : pad & 12;
                    buttons = (ushort)((buttons & ~15) | chosen);
                }
                contacts[i] = pad;
                if (neutralRequired[i])
                {
                    neutralRequired[i] = buttons != 0;
                    continue;
                }
                if (buttons != 0 && previous[i] == 0 && (candidate < 0 || i == active)) candidate = i;
                previous[i] = buttons;
            }
            if (active < 0 || previous[active] == 0)
            {
                // Allow one neutral read at handoff if the previous controller was held.
                // Preserve a simultaneous new edge for the next polling cycle.
                if (ownerHeld && candidate >= 0)
                {
                    previous[candidate] = 0;
                    candidate = -1;
                }
                if (candidate >= 0) active = candidate;
            }
            ushort result = active < 0 ? (ushort)0 : previous[active];
            if ((result & Back) == 0) backConsumed = false;
            return result;
        }
    }
}
