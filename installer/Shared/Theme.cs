using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal static class Theme
    {
        public static readonly Color SidebarTop = Color.FromArgb(16, 22, 42);
        public static readonly Color SidebarBottom = Color.FromArgb(31, 40, 74);
        public static readonly Color Accent = Color.FromArgb(91, 124, 250);
        public static readonly Color AccentHover = Color.FromArgb(72, 104, 234);
        public static readonly Color AccentSoft = Color.FromArgb(237, 241, 255);
        public static readonly Color Text = Color.FromArgb(20, 26, 46);
        public static readonly Color Muted = Color.FromArgb(99, 107, 128);
        public static readonly Color Line = Color.FromArgb(228, 232, 240);
        public static readonly Color Surface = Color.White;
        public static readonly Color Soft = Color.FromArgb(247, 249, 253);
        public static readonly Color Success = Color.FromArgb(32, 172, 108);
        public static readonly Color Danger = Color.FromArgb(224, 78, 78);

        public static Font UiFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        public static Font UiFont(float size)
        {
            return UiFont(size, FontStyle.Regular);
        }

        public static GraphicsPath RoundRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(1, radius * 2);
            if (diameter > bounds.Width) diameter = bounds.Width;
            if (diameter > bounds.Height) diameter = bounds.Height;
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RoundedButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public bool Primary { get; set; }
        public bool Danger { get; set; }

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.UiFont(9F);
            Size = new Size(104, 36);
            UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color back;
            Color fore;
            if (!Enabled)
            {
                back = Color.FromArgb(232, 235, 243);
                fore = Color.FromArgb(160, 166, 180);
            }
            else if (Primary)
            {
                back = _pressed ? Color.FromArgb(58, 88, 220) : (_hover ? Theme.AccentHover : Theme.Accent);
                fore = Color.White;
            }
            else if (Danger)
            {
                back = _pressed ? Color.FromArgb(196, 58, 58) : (_hover ? Color.FromArgb(210, 66, 66) : Theme.Danger);
                fore = Color.White;
            }
            else
            {
                back = _pressed ? Color.FromArgb(223, 228, 240) : (_hover ? Color.FromArgb(233, 237, 246) : Color.FromArgb(242, 244, 249));
                fore = Theme.Text;
            }

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(bounds, 8))
            using (SolidBrush brush = new SolidBrush(back))
            {
                g.FillPath(brush, path);
            }

            TextRenderer.DrawText(g, Text, Font, bounds, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class AccentProgressBar : Control
    {
        private int _value;

        public int Value
        {
            get { return _value; }
            set
            {
                int next = Math.Max(0, Math.Min(100, value));
                if (next != _value)
                {
                    _value = next;
                    Invalidate();
                }
            }
        }

        public AccentProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = 8;
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(track, Height / 2))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(232, 236, 245)))
            {
                g.FillPath(brush, path);
            }

            int fillWidth = (int)Math.Round((Width - 1) * (_value / 100.0));
            if (fillWidth > 2)
            {
                Rectangle fill = new Rectangle(0, 0, fillWidth, Height - 1);
                using (GraphicsPath path = Theme.RoundRect(fill, Height / 2))
                using (LinearGradientBrush brush = new LinearGradientBrush(fill,
                           Color.FromArgb(108, 138, 255), Theme.Accent, LinearGradientMode.Horizontal))
                {
                    g.FillPath(brush, path);
                }
            }
        }
    }

    internal sealed class SidebarPanel : Panel
    {
        private static readonly string[] StepNames = { "欢迎", "许可协议", "安装选项", "正在安装", "完成" };
        private int _stepIndex;

        public int StepIndex
        {
            get { return _stepIndex; }
            set
            {
                int next = Math.Max(0, Math.Min(StepNames.Length - 1, value));
                if (next != _stepIndex)
                {
                    _stepIndex = next;
                    Invalidate();
                }
            }
        }

        public SidebarPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.SidebarTop;
            Width = 240;
            Dock = DockStyle.Left;
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (LinearGradientBrush brush = new LinearGradientBrush(ClientRectangle,
                       Theme.SidebarTop, Theme.SidebarBottom, LinearGradientMode.Vertical))
            {
                g.FillRectangle(brush, ClientRectangle);
            }

            using (SolidBrush glow = new SolidBrush(Color.FromArgb(16, 124, 140, 255)))
            {
                g.FillEllipse(glow, Width - 150, -90, 260, 260);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(9, 255, 255, 255)))
            {
                g.FillEllipse(glow, -80, Height - 170, 220, 220);
            }

            Image logo = Branding.Logo;
            Rectangle logoBounds = new Rectangle(28, 30, 46, 46);
            if (logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, logoBounds);
            }
            else
            {
                using (GraphicsPath path = Theme.RoundRect(logoBounds, 11))
                using (SolidBrush brush = new SolidBrush(Theme.Accent))
                {
                    g.FillPath(brush, path);
                }
            }

            using (Font titleFont = Theme.UiFont(12F, FontStyle.Bold))
            using (SolidBrush titleBrush = new SolidBrush(Color.White))
            {
                g.DrawString("TPMT", titleFont, titleBrush, 86, 34);
            }
            using (Font subFont = Theme.UiFont(7.5F))
            using (SolidBrush subBrush = new SolidBrush(Color.FromArgb(150, 170, 190, 230)))
            {
                g.DrawString("权限管理工具", subFont, subBrush, 87, 56);
            }

            using (Pen divider = new Pen(Color.FromArgb(36, 255, 255, 255)))
            {
                g.DrawLine(divider, 28, 104, Width - 28, 104);
            }

            using (Font labelFont = Theme.UiFont(7.5F, FontStyle.Bold))
            using (SolidBrush labelBrush = new SolidBrush(Color.FromArgb(130, 150, 165, 205)))
            {
                g.DrawString("安 装 向 导", labelFont, labelBrush, 30, 122);
            }

            int y = 156;
            for (int i = 0; i < StepNames.Length; i++)
            {
                bool active = i == _stepIndex;
                bool done = i < _stepIndex;
                Color numberColor = active ? Color.White : (done ? Color.FromArgb(190, 205, 222, 255) : Color.FromArgb(120, 160, 172, 205));

                Rectangle circle = new Rectangle(30, y, 24, 24);
                if (active)
                {
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(46, Theme.Accent)))
                    {
                        g.FillEllipse(glow, circle.Left - 4, circle.Top - 4, circle.Width + 8, circle.Height + 8);
                    }
                    using (SolidBrush brush = new SolidBrush(Theme.Accent))
                    {
                        g.FillEllipse(brush, circle);
                    }
                }
                else if (done)
                {
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb(70, 120, 142, 250)))
                    {
                        g.FillEllipse(brush, circle);
                    }
                }
                else
                {
                    using (Pen pen = new Pen(Color.FromArgb(80, 255, 255, 255)))
                    {
                        g.DrawEllipse(pen, circle);
                    }
                }

                if (done)
                {
                    using (Pen check = new Pen(numberColor, 1.8f))
                    {
                        g.DrawLines(check, new Point[]
                        {
                            new Point(circle.Left + 6, circle.Top + 12),
                            new Point(circle.Left + 10, circle.Top + 16),
                            new Point(circle.Left + 18, circle.Top + 8)
                        });
                    }
                }
                else
                {
                    using (Font numberFont = Theme.UiFont(8F, FontStyle.Bold))
                    {
                        TextRenderer.DrawText(g, (i + 1).ToString(), numberFont, circle, numberColor,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }

                using (Font stepFont = Theme.UiFont(9.5F, active ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush stepBrush = new SolidBrush(active ? Color.White : Color.FromArgb(active ? 255 : 185, 210, 218, 240)))
                {
                    g.DrawString(StepNames[i], stepFont, stepBrush, 66, y + 2);
                }

                if (active)
                {
                    using (SolidBrush bar = new SolidBrush(Theme.Accent))
                    {
                        g.FillRectangle(bar, 0, y + 2, 3, 20);
                    }
                }

                y += 46;
            }

            using (Font footFont = Theme.UiFont(7.5F))
            using (SolidBrush footBrush = new SolidBrush(Color.FromArgb(120, 150, 165, 205)))
            {
                g.DrawString("版本 " + AppInfo.Version, footFont, footBrush, 30, Height - 66);
                g.DrawString("MIT License · 开源软件", footFont, footBrush, 30, Height - 48);
            }
        }
    }

    internal sealed class SuccessMark : Control
    {
        public SuccessMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(56, 56);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle circle = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(232, 248, 240)))
            {
                g.FillEllipse(brush, circle);
            }
            using (Pen pen = new Pen(Theme.Success, 2f))
            {
                g.DrawEllipse(pen, circle);
            }
            using (Pen check = new Pen(Theme.Success, 4f))
            {
                check.StartCap = LineCap.Round;
                check.EndCap = LineCap.Round;
                float cx = Width / 2f;
                float cy = Height / 2f;
                g.DrawLines(check, new PointF[]
                {
                    new PointF(cx - 12, cy),
                    new PointF(cx - 3, cy + 9),
                    new PointF(cx + 13, cy - 9)
                });
            }
        }
    }

    internal sealed class ContentCard : Panel
    {
        public ContentCard()
        {
            BackColor = Theme.Soft;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Theme.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 10))
            using (SolidBrush brush = new SolidBrush(Theme.Soft))
            {
                g.FillPath(brush, path);
            }
            using (SolidBrush bar = new SolidBrush(Theme.Accent))
            {
                g.FillRectangle(bar, 0, 16, 3, Height - 32);
            }
        }
    }
}
