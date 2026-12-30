using System.Runtime.InteropServices;

namespace GHelper.UI
{
    public class RTrackBar : TrackBar, IDirectionalControl
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Action? CommitAdjustment { get; set; }
        private bool directPower,pressed;
        private int dragOffset,stepButton,wheelRemainder;
        internal bool AdjustingPower=>pressed;

        // Fans + Power opts in. Other TrackBars retain native behavior.
        internal void EnablePowerInput()
        {
            directPower=true;
            SmallChange=LargeChange=1;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                     ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Invalidate();
        }

        internal readonly record struct PowerTrack(int Width,int Height,int Min,int Max)
        {
            internal int Button=>Math.Max(1,Math.Min(Width/6,Math.Max(Height,Width/9)));
            internal int Radius=>Math.Clamp(Height/3,3,Math.Max(3,Width/16));
            internal int Start=>Button+Radius+3;
            internal int Span=>Math.Max(1,Width-2*Start-1);
            internal int Thumb(int value)=>Start+(int)Math.Round(Span*(double)(value-Min)/Math.Max(1,Max-Min));
            internal int ValueAt(int x)=>Min+(int)Math.Round(Math.Clamp((x-Start)/(double)Span,0,1)*(Max-Min));
            internal int StepAt(int x)=>x<Button?-1:x>=Width-Button?1:0;
        }
        private PowerTrack Track=>new(ClientSize.Width,ClientSize.Height,Minimum,Maximum);
        private void PreviewPower(int value)
        {
            int next=Math.Clamp(value,Minimum,Maximum);
            if(next==Value)return;
            Value=next;
            OnScroll(EventArgs.Empty);
        }
        internal void CancelPowerInput()
        {
            if(!pressed)return;
            pressed=false;
            Capture=false;
            Invalidate();
        }
        private void FinishPowerInput()
        {
            if(!pressed)return;
            CancelPowerInput();
            if(Enabled && !Disposing && !IsDisposed)CommitAdjustment?.Invoke();
        }

        bool IDirectionalControl.Adjust(int direction)
        {
            if (CommitAdjustment == null || direction is not (4 or 8)) return false;
            if (pressed || !Enabled) return true;
            int next = Math.Clamp(Value + (direction == 4 ? -SmallChange : SmallChange), Minimum, Maximum);
            if (next != Value)
            {
                Value = next;
                OnScroll(EventArgs.Empty);
                CommitAdjustment();
            }
            return true;
        }

        private const int WM_PAINT = 0x000F;

        private const int TBM_GETCHANNELRECT = 0x041A;
        private const int TBM_GETTHUMBRECT = 0x0419;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        public RTrackBar()
        {
            DoubleBuffered = true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(directPower)
            {
                if(e is HandledMouseEventArgs handled)handled.Handled=true;
                if(pressed || !Enabled)return;
                wheelRemainder+=e.Delta;
                int ticks=wheelRemainder/120;
                wheelRemainder%=120;
                if(ticks!=0){PreviewPower(Value+ticks);CommitAdjustment?.Invoke();}
                return;
            }
            int before = Value;
            base.OnMouseWheel(e);
            if (Value != before) CommitAdjustment?.Invoke();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Announce($"{AccessibleName}, slider, {Value}");
        }

        protected override void OnValueChanged(EventArgs e)
        {
            base.OnValueChanged(e);
            if(directPower)Invalidate();
            if (Focused) Announce(Value.ToString());
        }

        private void Announce(string text)
        {
            try
            {
                AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.Other,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,
                    text);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            // Handle the promoted touch/mouse messages before the native trackbar
            // starts its page-repeat timer. Capture keeps a drag alive off the rail.
            if(directPower && Enabled)
            {
                int x=unchecked((short)(long)m.LParam);
                switch(m.Msg)
                {
                    case 0x0201: // WM_LBUTTONDOWN
                    case 0x0203: // WM_LBUTTONDBLCLK
                        Focus();
                        Capture=true;
                        pressed=true;
                        stepButton=Track.StepAt(x);
                        int offset=x-Track.Thumb(Value);
                        dragOffset=Math.Abs(offset)<=Track.Radius?offset:0;
                        if(stepButton==0)PreviewPower(Track.ValueAt(x-dragOffset));
                        Invalidate();
                        return;
                    case 0x0200 when pressed:
                        if(stepButton==0)PreviewPower(Track.ValueAt(x-dragOffset));
                        return;
                    case 0x0202 when pressed:
                        if(stepButton==0)PreviewPower(Track.ValueAt(x-dragOffset));
                        else if(Track.StepAt(x)==stepButton && ClientRectangle.Contains(x,unchecked((short)((long)m.LParam>>16))))
                            PreviewPower(Value+stepButton);
                        FinishPowerInput();
                        return;
                }
            }
            base.WndProc(ref m);

            if (m.Msg == WM_PAINT && !directPower)
            {
                PaintChannel();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!Capture && pressed)FinishPowerInput();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if(!directPower){base.OnPaint(e);return;}
            var track=Track;
            if(track.Width<48 || track.Height<8)return;
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int y=track.Height/2,x=track.Thumb(Value),r=track.Radius;
            Color accent=Enabled?RForm.CosmicAccent:RForm.chartGrid;
            using var rail=new Pen(RForm.chartGrid,Math.Max(3,r/2));
            using var active=new Pen(accent,rail.Width);
            using var fill=new SolidBrush(accent);
            using var core=new SolidBrush(Enabled?RForm.foreMain:RForm.chartGrid);
            g.DrawLine(rail,track.Start,y,track.Start+track.Span,y);
            g.DrawLine(active,track.Start,y,x,y);
            g.FillEllipse(fill,x-r,y-r,2*r,2*r);
            g.FillEllipse(core,x-r/2,y-r/2,r,r);
            using var glyph=new Pen(accent,Math.Max(2,r/5));
            foreach(int sign in new[]{-1,1})
            {
                int mid=sign<0?track.Button/2:track.Width-1-track.Button/2;
                int size=Math.Max(2,Math.Min(track.Button/4,r*2/3));
                g.DrawLine(glyph,mid-size,y,mid+size,y);
                if(sign>0)g.DrawLine(glyph,mid,y-size,mid,y+size);
            }
            if(Focused)ControlPaint.DrawFocusRectangle(g,ClientRectangle,RForm.foreMain,BackColor);
        }

        private void PaintChannel()
        {
            RECT channelRect = new();
            SendMessage(Handle, TBM_GETCHANNELRECT, 0, ref channelRect);

            RECT thumbRect = new();
            SendMessage(Handle, TBM_GETTHUMBRECT, 0, ref thumbRect);

            using var g = Graphics.FromHwnd(Handle);
            using var brush = new SolidBrush(RForm.chartGrid);

            int channelHeight = channelRect.Bottom - channelRect.Top;

            // Left part of channel (before thumb)
            if (thumbRect.Left > channelRect.Left)
            {
                g.FillRectangle(brush,
                    channelRect.Left, channelRect.Top,
                    thumbRect.Left - channelRect.Left, channelHeight);
            }

            // Right part of channel (after thumb)
            if (thumbRect.Right < channelRect.Right)
            {
                g.FillRectangle(brush,
                    thumbRect.Right, channelRect.Top,
                    channelRect.Right - thumbRect.Right, channelHeight);
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, ref RECT lParam);
    }
}
