using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal enum ButtonKind
    {
        Primary,
        Secondary,
        Tertiary
    }

    internal enum NoticeTone
    {
        Info,
        Warning,
        Error
    }

    internal enum FeatureKind
    {
        Shield,
        Folder,
        Bolt,
        Document
    }

    internal static class Theme
    {
        public static readonly Color Background = Color.White;
        public static readonly Color Sidebar = Color.FromArgb(246, 246, 248);
        public static readonly Color Card = Color.White;
        public static readonly Color CardBorder = Color.FromArgb(229, 229, 234);
        public static readonly Color Separator = Color.FromArgb(209, 209, 214);
        public static readonly Color Text = Color.FromArgb(29, 29, 31);
        public static readonly Color Secondary = Color.FromArgb(110, 110, 115);
        public static readonly Color Tertiary = Color.FromArgb(118, 118, 123);
        public static readonly Color Accent = Color.FromArgb(0, 113, 227);
        public static readonly Color AccentHover = Color.FromArgb(0, 102, 204);
        public static readonly Color AccentPressed = Color.FromArgb(0, 90, 180);
        public static readonly Color AccentSoft = Color.FromArgb(232, 242, 255);
        public static readonly Color Success = Color.FromArgb(52, 199, 89);
        public static readonly Color SuccessSoft = Color.FromArgb(234, 249, 239);
        public static readonly Color Danger = Color.FromArgb(215, 0, 21);
        public static readonly Color DangerHover = Color.FromArgb(184, 0, 18);
        public static readonly Color Warning = Color.FromArgb(138, 75, 0);
        public static readonly Color WarningSoft = Color.FromArgb(255, 248, 232);
        public static readonly Color WarningBorder = Color.FromArgb(242, 224, 184);
        public static readonly Color ControlSoft = Color.FromArgb(242, 242, 247);
        public static readonly Color ControlHover = Color.FromArgb(233, 233, 238);
        public static readonly Color DisabledFill = Color.FromArgb(242, 242, 247);
        public static readonly Color DisabledText = Color.FromArgb(174, 174, 178);

        private static string _uiFamily;

        public static string UiFamily
        {
            get
            {
                if (_uiFamily == null)
                {
                    _uiFamily = PickFamily(new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" });
                }
                return _uiFamily;
            }
        }

        private static string PickFamily(string[] candidates)
        {
            try
            {
                using (InstalledFontCollection fonts = new InstalledFontCollection())
                {
                    foreach (string candidate in candidates)
                    {
                        foreach (FontFamily family in fonts.Families)
                        {
                            if (string.Equals(family.Name, candidate, StringComparison.OrdinalIgnoreCase))
                            {
                                return candidate;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return candidates[candidates.Length - 1];
        }

        public static Font UiFont(float size)
        {
            return UiFont(size, FontStyle.Regular);
        }

        public static Font UiFont(float size, FontStyle style)
        {
            return new Font(UiFamily, size, style, GraphicsUnit.Point);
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
        private ButtonKind _kind;
        private bool _danger;

        public ButtonKind Kind
        {
            get { return _kind; }
            set
            {
                _kind = value;
                Invalidate();
            }
        }

        public bool Danger
        {
            get { return _danger; }
            set
            {
                _danger = value;
                Invalidate();
            }
        }

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.UiFont(10.5F, FontStyle.Bold);
            Size = new Size(120, 40);
            UseVisualStyleBackColor = false;
            AccessibleRole = AccessibleRole.PushButton;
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

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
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
            g.Clear(Theme.Background);

            Color back;
            Color fore;
            bool filled = true;

            if (!Enabled)
            {
                back = Theme.DisabledFill;
                fore = Theme.DisabledText;
            }
            else if (_danger)
            {
                back = _pressed ? Color.FromArgb(198, 42, 34) : (_hover ? Theme.DangerHover : Theme.Danger);
                fore = Color.White;
            }
            else if (_kind == ButtonKind.Primary)
            {
                back = _pressed ? Theme.AccentPressed : (_hover ? Theme.AccentHover : Theme.Accent);
                fore = Color.White;
            }
            else if (_kind == ButtonKind.Tertiary)
            {
                back = _pressed ? Theme.AccentSoft : (_hover ? Theme.AccentSoft : Color.Transparent);
                fore = Enabled ? Theme.Accent : Theme.DisabledText;
                filled = _hover || _pressed;
            }
            else
            {
                back = _pressed ? Color.FromArgb(223, 223, 228) : (_hover ? Theme.ControlHover : Theme.ControlSoft);
                fore = Theme.Text;
            }

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            if (filled)
            {
                using (GraphicsPath path = Theme.RoundRect(bounds, 10))
                using (SolidBrush brush = new SolidBrush(back))
                {
                    g.FillPath(brush, path);
                }
            }

            if (Focused && ShowFocusCues)
            {
                Color ring = (_kind == ButtonKind.Primary || _danger) ? Color.White : Theme.Accent;
                using (Pen pen = new Pen(Color.FromArgb(220, ring), 2f))
                using (GraphicsPath path = Theme.RoundRect(new Rectangle(2, 2, Width - 5, Height - 5), 8))
                {
                    g.DrawPath(pen, path);
                }
            }

            TextRenderer.DrawText(g, Text, Font, bounds, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                OnCheckedChanged(EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.Selectable, true);
            Size = new Size(46, 28);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        internal void Toggle()
        {
            if (!Enabled) return;
            Checked = !Checked;
        }

        private void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (CanFocus) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            Toggle();
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Toggle();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SwitchAccessibleObject(this);
        }

        private sealed class SwitchAccessibleObject : ControlAccessibleObject
        {
            private readonly ToggleSwitch _owner;

            public SwitchAccessibleObject(ToggleSwitch owner) : base(owner)
            {
                _owner = owner;
            }

            public override AccessibleRole Role
            {
                get { return AccessibleRole.CheckButton; }
            }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates state = base.State;
                    if (_owner.Checked) state |= AccessibleStates.Checked;
                    return state;
                }
            }

            public override string DefaultAction
            {
                get { return "切换"; }
            }

            public override void DoDefaultAction()
            {
                _owner.Toggle();
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            Color trackColor = !Enabled
                ? Theme.DisabledFill
                : (_checked ? Theme.Accent : Color.FromArgb(233, 233, 235));
            Color borderColor = !Enabled
                ? Theme.CardBorder
                : (_checked ? Theme.Accent : Color.FromArgb(209, 209, 214));

            using (GraphicsPath path = Theme.RoundRect(track, Height / 2))
            using (SolidBrush brush = new SolidBrush(trackColor))
            {
                g.FillPath(brush, path);
            }
            using (GraphicsPath path = Theme.RoundRect(track, Height / 2))
            using (Pen pen = new Pen(borderColor))
            {
                g.DrawPath(pen, path);
            }

            int knob = Height - 4;
            int knobX = _checked ? Width - knob - 2 : 2;
            Rectangle shadow = new Rectangle(knobX, 3, knob, knob);
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(30, 0, 0, 0)))
            {
                g.FillEllipse(brush, shadow);
            }

            Rectangle knobRect = new Rectangle(knobX, 2, knob, knob);
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.FillEllipse(brush, knobRect);
            }
            using (Pen pen = new Pen(Color.FromArgb(80, 0, 0, 0)))
            {
                g.DrawEllipse(pen, knobRect);
            }

            if (Focused && ShowFocusCues)
            {
                using (Pen pen = new Pen(Theme.Accent, 2f))
                using (GraphicsPath path = Theme.RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), (Height - 3) / 2))
                {
                    g.DrawPath(pen, path);
                }
            }
        }
    }

    internal sealed class AppleCheckBox : Control
    {
        private bool _checked;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                OnCheckedChanged(EventArgs.Empty);
            }
        }

        public AppleCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.Selectable, true);
            Font = Theme.UiFont(10F);
            ForeColor = Theme.Text;
            BackColor = Color.Transparent;
            Height = 24;
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.CheckButton;
            RecalculateSize();
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value;
                RecalculateSize();
                Invalidate();
            }
        }

        private void RecalculateSize()
        {
            Size textSize = TextRenderer.MeasureText(Text ?? "", Font);
            Width = 28 + textSize.Width;
            Height = Math.Max(24, textSize.Height + 4);
        }

        internal void Toggle()
        {
            if (!Enabled) return;
            Checked = !Checked;
        }

        private void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (CanFocus) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            Toggle();
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Toggle();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new CheckAccessibleObject(this);
        }

        private sealed class CheckAccessibleObject : ControlAccessibleObject
        {
            private readonly AppleCheckBox _owner;

            public CheckAccessibleObject(AppleCheckBox owner) : base(owner)
            {
                _owner = owner;
            }

            public override AccessibleRole Role
            {
                get { return AccessibleRole.CheckButton; }
            }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates state = base.State;
                    if (_owner.Checked) state |= AccessibleStates.Checked;
                    return state;
                }
            }

            public override string DefaultAction
            {
                get { return "切换"; }
            }

            public override void DoDefaultAction()
            {
                _owner.Toggle();
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            int boxSize = 20;
            Rectangle box = new Rectangle(0, (Height - boxSize) / 2, boxSize, boxSize);

            if (_checked)
            {
                using (GraphicsPath path = Theme.RoundRect(box, 6))
                using (SolidBrush brush = new SolidBrush(Enabled ? Theme.Accent : Theme.DisabledText))
                {
                    g.FillPath(brush, path);
                }
                using (Pen pen = new Pen(Color.White, 2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new Point[]
                    {
                        new Point(box.Left + 5, box.Top + 10),
                        new Point(box.Left + 9, box.Top + 14),
                        new Point(box.Left + 15, box.Top + 7)
                    });
                }
            }
            else
            {
                using (GraphicsPath path = Theme.RoundRect(box, 6))
                using (SolidBrush brush = new SolidBrush(Color.White))
                {
                    g.FillPath(brush, path);
                }
                using (GraphicsPath path = Theme.RoundRect(box, 6))
                using (Pen pen = new Pen(Color.FromArgb(199, 199, 204)))
                {
                    g.DrawPath(pen, path);
                }
            }

            if (Focused && ShowFocusCues)
            {
                using (Pen pen = new Pen(Theme.Accent, 2f))
                using (GraphicsPath path = Theme.RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), 8))
                {
                    g.DrawPath(pen, path);
                }
            }

            Rectangle textBounds = new Rectangle(28, 0, Math.Max(0, Width - 28), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, textBounds, Enabled ? ForeColor : Theme.DisabledText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class RoundedTextField : Panel
    {
        private readonly TextBox _inner;
        private bool _focused;

        public TextBox Inner
        {
            get { return _inner; }
        }

        public override string Text
        {
            get { return _inner.Text; }
            set { _inner.Text = value; }
        }

        public RoundedTextField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = 44;
            AccessibleRole = AccessibleRole.Pane;

            _inner = new TextBox();
            _inner.BorderStyle = BorderStyle.None;
            _inner.Font = Theme.UiFont(10.5F);
            _inner.ForeColor = Theme.Text;
            _inner.BackColor = Color.White;
            _inner.TabStop = true;
            _inner.Enter += delegate
            {
                _focused = true;
                Invalidate();
            };
            _inner.Leave += delegate
            {
                _focused = false;
                Invalidate();
            };
            _inner.TextChanged += delegate { OnTextChanged(EventArgs.Empty); };
            Controls.Add(_inner);
            LayoutInner();
        }

        public void FocusInput()
        {
            _inner.Focus();
            _inner.SelectAll();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_inner == null) return;
            LayoutInner();
            Invalidate();
        }

        private void LayoutInner()
        {
            if (_inner == null) return;
            _inner.Left = 14;
            _inner.Width = Math.Max(20, Width - 28);
            _inner.Top = Math.Max(0, (Height - _inner.Height) / 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _inner.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(bounds, 10))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.FillPath(brush, path);
            }

            using (GraphicsPath path = Theme.RoundRect(bounds, 10))
            using (Pen pen = new Pen(_focused ? Theme.Accent : Theme.CardBorder, _focused ? 1.6f : 1f))
            {
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class AppleProgressBar : Control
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

        public AppleProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Height = 6;
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.ProgressBar;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ProgressAccessibleObject(this);
        }

        private sealed class ProgressAccessibleObject : ControlAccessibleObject
        {
            private readonly AppleProgressBar _owner;

            public ProgressAccessibleObject(AppleProgressBar owner) : base(owner)
            {
                _owner = owner;
            }

            public override AccessibleRole Role
            {
                get { return AccessibleRole.ProgressBar; }
            }

            public override string Value
            {
                get { return _owner.Value + "%"; }
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(track, Height / 2))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(229, 229, 234)))
            {
                g.FillPath(brush, path);
            }

            int fillWidth = (int)Math.Round((Width - 1) * (_value / 100.0));
            if (fillWidth > 2)
            {
                Rectangle fill = new Rectangle(0, 0, fillWidth, Height - 1);
                using (GraphicsPath path = Theme.RoundRect(fill, Height / 2))
                using (SolidBrush brush = new SolidBrush(Theme.Accent))
                {
                    g.FillPath(brush, path);
                }
            }
        }
    }

    internal sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(bounds, 14))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.FillPath(brush, path);
            }
            using (GraphicsPath path = Theme.RoundRect(bounds, 14))
            using (Pen pen = new Pen(Theme.CardBorder))
            {
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class NoticeBar : Control
    {
        private string _message;
        private NoticeTone _tone;

        public string Message
        {
            get { return _message; }
            set
            {
                _message = value;
                Text = value;
                Invalidate();
            }
        }

        public NoticeTone Tone
        {
            get { return _tone; }
            set
            {
                _tone = value;
                Invalidate();
            }
        }

        public NoticeBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Height = 40;
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.StaticText;
            Font = Theme.UiFont(9.5F);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Color fill;
            Color border;
            Color iconColor;
            if (_tone == NoticeTone.Error)
            {
                fill = Color.FromArgb(255, 242, 241);
                border = Color.FromArgb(245, 208, 204);
                iconColor = Theme.Danger;
            }
            else if (_tone == NoticeTone.Warning)
            {
                fill = Theme.WarningSoft;
                border = Theme.WarningBorder;
                iconColor = Theme.Warning;
            }
            else
            {
                fill = Color.FromArgb(242, 247, 255);
                border = Color.FromArgb(214, 230, 255);
                iconColor = Theme.Accent;
            }

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(bounds, 10))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }
            using (GraphicsPath path = Theme.RoundRect(bounds, 10))
            using (Pen pen = new Pen(border))
            {
                g.DrawPath(pen, path);
            }

            Rectangle icon = new Rectangle(14, (Height - 18) / 2, 18, 18);
            using (SolidBrush brush = new SolidBrush(iconColor))
            {
                g.FillEllipse(brush, icon);
            }
            using (Font letterFont = Theme.UiFont(8F, FontStyle.Bold))
            {
                string letter = _tone == NoticeTone.Info ? "i" : "!";
                TextRenderer.DrawText(g, letter, letterFont, icon, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            Rectangle textBounds = new Rectangle(40, 0, Math.Max(0, Width - 52), Height);
            TextRenderer.DrawText(g, _message ?? "", Font, textBounds,
                _tone == NoticeTone.Warning ? Theme.Warning : Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class StepSidebar : Panel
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

        public StepSidebar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Sidebar;
            Width = 240;
            Dock = DockStyle.Left;
            AccessibleName = "安装步骤";
            AccessibleRole = AccessibleRole.Pane;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Sidebar);

            using (Pen border = new Pen(Theme.CardBorder))
            {
                g.DrawLine(border, Width - 1, 0, Width - 1, Height);
            }

            Image logo = Branding.Logo;
            Rectangle logoBounds = new Rectangle(28, 36, 50, 50);
            if (logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, logoBounds);
            }

            using (Font productFont = Theme.UiFont(14F, FontStyle.Bold))
            using (SolidBrush productBrush = new SolidBrush(Theme.Text))
            {
                g.DrawString("TPMT", productFont, productBrush, 92, 39);
            }
            using (Font subtitleFont = Theme.UiFont(9F))
            using (SolidBrush subtitleBrush = new SolidBrush(Theme.Secondary))
            {
                g.DrawString("权限管理工具", subtitleFont, subtitleBrush, 92, 64);
            }

            using (Font captionFont = Theme.UiFont(8.5F, FontStyle.Bold))
            using (SolidBrush captionBrush = new SolidBrush(Theme.Tertiary))
            {
                g.DrawString("安装向导", captionFont, captionBrush, 28, 116);
            }

            int y = 146;
            for (int i = 0; i < StepNames.Length; i++)
            {
                bool active = i == _stepIndex;
                bool done = i < _stepIndex;

                if (active)
                {
                    Rectangle pill = new Rectangle(14, y - 4, Width - 28, 38);
                    using (GraphicsPath path = Theme.RoundRect(pill, 10))
                    using (SolidBrush brush = new SolidBrush(Color.White))
                    {
                        g.FillPath(brush, path);
                    }
                    using (GraphicsPath path = Theme.RoundRect(pill, 10))
                    using (Pen pen = new Pen(Theme.CardBorder))
                    {
                        g.DrawPath(pen, path);
                    }
                }

                Rectangle circle = new Rectangle(30, y + 6, 22, 22);
                if (active)
                {
                    using (SolidBrush brush = new SolidBrush(Theme.Accent))
                    {
                        g.FillEllipse(brush, circle);
                    }
                }
                else if (done)
                {
                    using (SolidBrush brush = new SolidBrush(Theme.AccentSoft))
                    {
                        g.FillEllipse(brush, circle);
                    }
                }
                else
                {
                    using (Pen pen = new Pen(Color.FromArgb(199, 199, 204)))
                    {
                        g.DrawEllipse(pen, circle);
                    }
                }

                if (done)
                {
                    using (Pen check = new Pen(Theme.Accent, 1.7f))
                    {
                        check.StartCap = LineCap.Round;
                        check.EndCap = LineCap.Round;
                        g.DrawLines(check, new Point[]
                        {
                            new Point(circle.Left + 6, circle.Top + 11),
                            new Point(circle.Left + 10, circle.Top + 15),
                            new Point(circle.Left + 17, circle.Top + 7)
                        });
                    }
                }
                else
                {
                    using (Font numberFont = Theme.UiFont(8F, FontStyle.Bold))
                    {
                        TextRenderer.DrawText(g, (i + 1).ToString(), numberFont, circle,
                            active ? Color.White : Theme.Tertiary,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }

                using (Font stepFont = Theme.UiFont(10F, active ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush stepBrush = new SolidBrush(active ? Theme.Text : (done ? Theme.Secondary : Theme.Tertiary)))
                {
                    g.DrawString(StepNames[i], stepFont, stepBrush, 62, y + 7);
                }

                y += 44;
            }

            using (Pen line = new Pen(Theme.CardBorder))
            {
                g.DrawLine(line, 28, Height - 80, Width - 28, Height - 80);
            }
            using (Font footFont = Theme.UiFont(8F))
            using (SolidBrush footBrush = new SolidBrush(Theme.Tertiary))
            {
                g.DrawString("版本 " + AppInfo.Version, footFont, footBrush, 28, Height - 64);
                g.DrawString("MIT License", footFont, footBrush, 28, Height - 46);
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
            Size = new Size(64, 64);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle circle = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush brush = new SolidBrush(Theme.SuccessSoft))
            {
                g.FillEllipse(brush, circle);
            }
            using (Pen pen = new Pen(Color.FromArgb(120, Theme.Success), 1.4f))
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
                    new PointF(cx - 13, cy),
                    new PointF(cx - 4, cy + 9),
                    new PointF(cx + 14, cy - 10)
                });
            }
        }
    }

    internal sealed class TagBadge : Control
    {
        public TagBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(44, 20);
            Font = Theme.UiFont(8F, FontStyle.Bold);
            AccessibleRole = AccessibleRole.StaticText;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.RoundRect(bounds, 6))
            using (SolidBrush brush = new SolidBrush(Theme.AccentSoft))
            {
                g.FillPath(brush, path);
            }
            TextRenderer.DrawText(g, Text ?? "", Font, bounds, Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class FeatureRow : Control
    {
        private readonly FeatureKind _kind;

        public FeatureRow(FeatureKind kind, string text)
        {
            _kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = 40;
            Text = text;
            Font = Theme.UiFont(10F, FontStyle.Regular);
            ForeColor = Theme.Text;
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);

            Rectangle iconBounds = new Rectangle(0, 5, 30, 30);
            using (GraphicsPath path = Theme.RoundRect(iconBounds, 8))
            using (SolidBrush brush = new SolidBrush(Theme.AccentSoft))
            {
                g.FillPath(brush, path);
            }
            DrawGlyph(g, iconBounds);

            Rectangle textBounds = new Rectangle(42, 0, Math.Max(0, Width - 42), Height);
            TextRenderer.DrawText(g, Text ?? "", Font, textBounds, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis);
        }

        private void DrawGlyph(Graphics g, Rectangle bounds)
        {
            using (Pen pen = new Pen(Theme.Accent, 1.6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (_kind == FeatureKind.Shield)
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddLine(8, 8, 22, 8);
                        path.AddLine(22, 8, 22, 16);
                        path.AddLine(22, 16, 15, 24);
                        path.AddLine(15, 24, 8, 16);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                }
                else if (_kind == FeatureKind.Folder)
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddLine(8, 12, 8, 22);
                        path.AddLine(8, 22, 22, 22);
                        path.AddLine(22, 22, 22, 12);
                        path.AddLine(22, 12, 15, 12);
                        path.AddLine(15, 12, 13, 9);
                        path.AddLine(13, 9, 8, 9);
                        path.CloseFigure();
                        g.DrawPath(pen, path);
                    }
                }
                else if (_kind == FeatureKind.Bolt)
                {
                    g.DrawLines(pen, new Point[]
                    {
                        new Point(16, 7),
                        new Point(9, 17),
                        new Point(14, 17),
                        new Point(12, 24),
                        new Point(20, 13),
                        new Point(15, 13),
                        new Point(16, 7)
                    });
                }
                else
                {
                    using (GraphicsPath path = Theme.RoundRect(new Rectangle(9, 8, 13, 17), 3))
                    {
                        g.DrawPath(pen, path);
                    }
                    g.DrawLine(pen, 12, 14, 19, 14);
                    g.DrawLine(pen, 12, 18, 19, 18);
                }
            }
        }
    }
}
