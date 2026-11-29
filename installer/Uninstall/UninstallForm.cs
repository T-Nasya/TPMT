using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal sealed class UninstallHeader : Panel
    {
        public UninstallHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            Dock = DockStyle.Top;
            Height = 96;
            BackColor = Theme.SidebarTop;
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush brush = new LinearGradientBrush(ClientRectangle,
                       Theme.SidebarTop, Theme.SidebarBottom, LinearGradientMode.Horizontal))
            {
                g.FillRectangle(brush, ClientRectangle);
            }
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(20, 124, 140, 255)))
            {
                g.FillEllipse(glow, Width - 120, -80, 220, 220);
            }

            Image logo = Branding.Logo;
            if (logo != null) g.DrawImage(logo, new Rectangle(26, 24, 46, 46));

            using (Font title = Theme.UiFont(15F, FontStyle.Bold))
            using (SolidBrush brush = new SolidBrush(Color.White))
            {
                g.DrawString("卸载 TPMT", title, brush, 88, 26);
            }
            using (Font sub = Theme.UiFont(8.5F))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(160, 180, 198, 238)))
            {
                g.DrawString(AppInfo.ProductFullName + " · " + AppInfo.Version, sub, brush, 89, 56);
            }
        }
    }

    internal sealed class UninstallForm : Form
    {
        private readonly SetupLog _log;
        private readonly string _installDir;
        private CheckBox _chkData;
        private CheckBox _chkService;
        private Label _lblStatus;
        private AccentProgressBar _progress;
        private RoundedButton _btnUninstall;
        private RoundedButton _btnCancel;
        private bool _working;

        public UninstallForm(string installDir, SetupLog log)
        {
            _installDir = installDir;
            _log = log;

            Text = "卸载 " + AppInfo.ProductName;
            ClientSize = new Size(560, 420);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = Theme.UiFont(9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Icon = Branding.AppIcon();

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Color.White;
            body.Padding = new Padding(30, 20, 30, 10);

            UninstallHeader header = new UninstallHeader();

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 74;
            footer.BackColor = Color.White;
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            Controls.Add(body);
            Controls.Add(header);
            Controls.Add(footer);

            Label intro = new Label();
            intro.Text = "将从以下位置移除 TPMT 及其组件：";
            intro.Font = Theme.UiFont(9F);
            intro.ForeColor = Theme.Muted;
            intro.AutoSize = true;
            intro.Location = new Point(30, 112);
            Controls.Add(intro);

            Panel pathBox = new Panel();
            pathBox.Location = new Point(30, 138);
            pathBox.Size = new Size(500, 40);
            pathBox.BackColor = Theme.Soft;
            Controls.Add(pathBox);

            Label path = new Label();
            path.Text = _installDir;
            path.Font = Theme.UiFont(9F, FontStyle.Bold);
            path.ForeColor = Theme.Text;
            path.AutoSize = false;
            path.AutoEllipsis = true;
            path.Location = new Point(12, 11);
            path.Size = new Size(476, 20);
            pathBox.Controls.Add(path);

            Label note = new Label();
            note.Text = "程序文件、开始菜单与桌面快捷方式、安装信息将被删除。";
            note.Font = Theme.UiFont(8.5F);
            note.ForeColor = Theme.Muted;
            note.AutoSize = true;
            note.Location = new Point(30, 190);
            Controls.Add(note);

            _chkData = new CheckBox();
            _chkData.Text = "同时删除运行日志与个人设置（%ProgramData%\\TPMT、%AppData%\\TPMT）";
            _chkData.Font = Theme.UiFont(8.8F);
            _chkData.ForeColor = Theme.Text;
            _chkData.AutoSize = true;
            _chkData.Location = new Point(30, 222);
            _chkData.Checked = false;
            _chkData.FlatStyle = FlatStyle.System;
            Controls.Add(_chkData);

            _chkService = new CheckBox();
            _chkService.Text = "停止并删除 LocalSystem 常驻代理服务";
            _chkService.Font = Theme.UiFont(8.8F);
            _chkService.ForeColor = Theme.Text;
            _chkService.AutoSize = true;
            _chkService.Location = new Point(30, 252);
            _chkService.Checked = ServiceHelper.Exists();
            _chkService.Enabled = false;
            _chkService.Text = _chkService.Checked
                ? "停止并删除 LocalSystem 常驻代理服务（必需）"
                : "常驻代理服务未安装";
            _chkService.FlatStyle = FlatStyle.System;
            Controls.Add(_chkService);

            _lblStatus = new Label();
            _lblStatus.Text = "准备就绪。";
            _lblStatus.Font = Theme.UiFont(8.5F);
            _lblStatus.ForeColor = Theme.Muted;
            _lblStatus.AutoSize = true;
            _lblStatus.Location = new Point(30, 294);
            Controls.Add(_lblStatus);

            _progress = new AccentProgressBar();
            _progress.Location = new Point(30, 320);
            _progress.Size = new Size(500, 8);
            _progress.Value = 0;
            Controls.Add(_progress);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Right;
            flow.Width = 300;
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.WrapContents = false;
            flow.BackColor = Color.Transparent;
            flow.Padding = new Padding(0, 19, 30, 0);
            footer.Controls.Add(flow);

            _btnUninstall = new RoundedButton();
            _btnUninstall.Danger = true;
            _btnUninstall.Text = "卸载";
            _btnUninstall.Size = new Size(104, 36);
            _btnUninstall.Margin = new Padding(10, 0, 0, 0);
            _btnUninstall.Click += delegate { StartUninstall(); };
            flow.Controls.Add(_btnUninstall);

            _btnCancel = new RoundedButton();
            _btnCancel.Text = "取消";
            _btnCancel.Size = new Size(84, 36);
            _btnCancel.Margin = new Padding(10, 0, 0, 0);
            _btnCancel.Click += delegate
            {
                if (_working) return;
                Close();
            };
            flow.Controls.Add(_btnCancel);

            AcceptButton = _btnUninstall;
            CancelButton = _btnCancel;
        }

        private void StartUninstall()
        {
            if (_working) return;
            if (MessageBox.Show(this, "确定要卸载 " + AppInfo.ProductName + " 吗？", AppInfo.ProductName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            _working = true;
            _btnUninstall.Enabled = false;
            _btnCancel.Enabled = false;
            _lblStatus.Text = "正在卸载…";
            _progress.Value = 0;

            UninstallOptions options = new UninstallOptions();
            options.InstallDir = _installDir;
            options.RemoveService = _chkService.Checked;
            options.RemoveData = _chkData.Checked;

            Thread thread = new Thread(delegate()
            {
                try
                {
                    UninstallResult result = UninstallEngine.Uninstall(options, _log, OnProgress);
                    Ui(delegate
                    {
                        if (result.SelfDeleteRequired) UninstallEngine.ScheduleRemoval(_installDir);
                        _progress.Value = 100;
                        _lblStatus.Text = "卸载完成。";
                        if (result.Warnings.Count > 0)
                        {
                            MessageBox.Show(this, "卸载已完成，但存在以下提示：\r\n\r\n" + string.Join("\r\n", result.Warnings.ToArray()),
                                AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        Close();
                    });
                }
                catch (Exception ex)
                {
                    _log.Write("卸载失败：" + ex);
                    Ui(delegate
                    {
                        _working = false;
                        _btnUninstall.Enabled = true;
                        _btnCancel.Enabled = true;
                        _lblStatus.Text = "卸载失败。";
                        MessageBox.Show(this, "卸载失败：\r\n" + ex.Message + "\r\n\r\n日志：\r\n" + _log.FilePath,
                            AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        private void OnProgress(int percent, string message)
        {
            Ui(delegate
            {
                _progress.Value = percent;
                _lblStatus.Text = message;
            });
        }

        private void Ui(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_working && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
