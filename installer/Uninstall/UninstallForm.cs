using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal sealed class UninstallForm : Form
    {
        private const int ContentWidth = 600;

        private readonly SetupLog _log;
        private readonly string _installDir;
        private readonly ToggleSwitch _chkData;
        private readonly bool _serviceInstalled;
        private readonly Label _lblStatus;
        private readonly AppleProgressBar _progress;
        private readonly RoundedButton _btnUninstall;
        private readonly RoundedButton _btnCancel;
        private bool _working;

        public UninstallForm(string installDir, SetupLog log)
        {
            _installDir = installDir;
            _log = log;

            Text = "卸载 " + AppInfo.ProductName;
            ClientSize = new Size(680, 500);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = Theme.UiFont(9.5F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            KeyPreview = true;
            Icon = Branding.AppIcon();

            SuspendLayout();

            PictureBox logo = new PictureBox();
            logo.Image = Branding.Logo;
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Location = new Point(40, 30);
            logo.Size = new Size(64, 64);
            logo.BackColor = Color.White;
            Controls.Add(logo);

            Label eyebrow = new Label();
            eyebrow.Text = "TPMT · 卸载程序";
            eyebrow.Font = Theme.UiFont(8.5F, FontStyle.Bold);
            eyebrow.ForeColor = Theme.Secondary;
            eyebrow.AutoSize = true;
            eyebrow.Location = new Point(120, 16);
            eyebrow.BackColor = Color.White;
            Controls.Add(eyebrow);

            Label title = new Label();
            title.Text = "卸载 TPMT";
            title.Font = Theme.UiFont(24F, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Location = new Point(120, 32);
            title.BackColor = Color.White;
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = AppInfo.ProductFullName + " · 版本 " + AppInfo.Version;
            subtitle.Font = Theme.UiFont(10.5F);
            subtitle.ForeColor = Theme.Secondary;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(120, 78);
            subtitle.BackColor = Color.White;
            Controls.Add(subtitle);

            Label intro = new Label();
            intro.Text = "将从以下位置移除 TPMT 及其组件。";
            intro.Font = Theme.UiFont(10F);
            intro.ForeColor = Theme.Secondary;
            intro.AutoSize = true;
            intro.Location = new Point(40, 126);
            intro.BackColor = Color.White;
            Controls.Add(intro);

            CardPanel pathCard = new CardPanel();
            pathCard.Location = new Point(40, 152);
            pathCard.Size = new Size(ContentWidth, 56);
            Controls.Add(pathCard);

            Label path = new Label();
            path.Text = _installDir;
            path.Font = Theme.UiFont(10F, FontStyle.Bold);
            path.ForeColor = Theme.Text;
            path.AutoSize = false;
            path.AutoEllipsis = true;
            path.Location = new Point(20, 18);
            path.Size = new Size(ContentWidth - 40, 20);
            path.BackColor = Color.White;
            pathCard.Controls.Add(path);

            CardPanel options = new CardPanel();
            options.Location = new Point(40, 224);
            options.Size = new Size(ContentWidth, 128);
            Controls.Add(options);

            _chkData = new ToggleSwitch();
            _chkData.Location = new Point(ContentWidth - 20 - 46, 22);
            _chkData.AccessibleName = "同时删除运行日志与个人设置";
            options.Controls.Add(_chkData);

            Label dataTitle = new Label();
            dataTitle.Text = "同时删除运行日志与个人设置";
            dataTitle.Font = Theme.UiFont(10.5F, FontStyle.Bold);
            dataTitle.ForeColor = Theme.Text;
            dataTitle.AutoSize = true;
            dataTitle.Location = new Point(20, 16);
            dataTitle.BackColor = Color.White;
            options.Controls.Add(dataTitle);

            Label dataSubtitle = new Label();
            dataSubtitle.Text = "包括 %ProgramData%\\TPMT 与 %AppData%\\TPMT";
            dataSubtitle.Font = Theme.UiFont(9F);
            dataSubtitle.ForeColor = Theme.Secondary;
            dataSubtitle.AutoSize = true;
            dataSubtitle.Location = new Point(20, 37);
            dataSubtitle.BackColor = Color.White;
            options.Controls.Add(dataSubtitle);

            Panel separator = new Panel();
            separator.BackColor = Theme.Separator;
            separator.Location = new Point(20, 64);
            separator.Size = new Size(ContentWidth - 40, 1);
            options.Controls.Add(separator);

            bool serviceInstalled = ServiceHelper.Exists();
            _serviceInstalled = serviceInstalled;

            Label serviceState = new Label();
            serviceState.Text = serviceInstalled ? "将删除" : "未安装";
            serviceState.Font = Theme.UiFont(9.5F, FontStyle.Bold);
            serviceState.ForeColor = serviceInstalled ? Theme.Secondary : Theme.Tertiary;
            serviceState.AutoSize = false;
            serviceState.TextAlign = ContentAlignment.MiddleRight;
            serviceState.Location = new Point(ContentWidth - 20 - 80, 80);
            serviceState.Size = new Size(80, 20);
            serviceState.BackColor = Color.White;
            options.Controls.Add(serviceState);

            Label serviceTitle = new Label();
            serviceTitle.Text = "停止并删除常驻代理服务";
            serviceTitle.Font = Theme.UiFont(10.5F, FontStyle.Bold);
            serviceTitle.ForeColor = Theme.Text;
            serviceTitle.AutoSize = true;
            serviceTitle.Location = new Point(20, 78);
            serviceTitle.BackColor = Color.White;
            options.Controls.Add(serviceTitle);

            Label serviceSubtitle = new Label();
            serviceSubtitle.Text = serviceInstalled
                ? "卸载时将停止并删除该服务"
                : "未安装代理服务";
            serviceSubtitle.Font = Theme.UiFont(9F);
            serviceSubtitle.ForeColor = Theme.Secondary;
            serviceSubtitle.AutoSize = true;
            serviceSubtitle.Location = new Point(20, 99);
            serviceSubtitle.BackColor = Color.White;
            options.Controls.Add(serviceSubtitle);

            _lblStatus = new Label();
            _lblStatus.Text = "准备就绪。";
            _lblStatus.Font = Theme.UiFont(9.5F);
            _lblStatus.ForeColor = Theme.Secondary;
            _lblStatus.AutoSize = false;
            _lblStatus.AutoEllipsis = true;
            _lblStatus.Location = new Point(40, 370);
            _lblStatus.Size = new Size(ContentWidth, 18);
            _lblStatus.BackColor = Color.White;
            Controls.Add(_lblStatus);

            _progress = new AppleProgressBar();
            _progress.Location = new Point(40, 394);
            _progress.Size = new Size(ContentWidth, 6);
            _progress.Value = 0;
            Controls.Add(_progress);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 76;
            footer.BackColor = Color.White;
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Separator)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Controls.Add(footer);

            Label footerNote = new Label();
            footerNote.Text = "程序文件、开始菜单与桌面快捷方式、安装信息将被删除。";
            footerNote.Font = Theme.UiFont(8.5F);
            footerNote.ForeColor = Theme.Tertiary;
            footerNote.AutoSize = true;
            footerNote.Location = new Point(40, 31);
            footerNote.BackColor = Color.White;
            footer.Controls.Add(footerNote);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Right;
            flow.Width = 280;
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.WrapContents = false;
            flow.BackColor = Color.Transparent;
            flow.Padding = new Padding(0, 18, 40, 0);
            footer.Controls.Add(flow);

            _btnUninstall = new RoundedButton();
            _btnUninstall.Kind = ButtonKind.Primary;
            _btnUninstall.Danger = true;
            _btnUninstall.Text = "卸载";
            _btnUninstall.Size = new Size(104, 40);
            _btnUninstall.Margin = new Padding(0);
            _btnUninstall.Click += delegate { StartUninstall(); };
            flow.Controls.Add(_btnUninstall);

            _btnCancel = new RoundedButton();
            _btnCancel.Kind = ButtonKind.Secondary;
            _btnCancel.Text = "取消";
            _btnCancel.Size = new Size(96, 40);
            _btnCancel.Margin = new Padding(10, 0, 0, 0);
            _btnCancel.Click += delegate
            {
                if (_working) return;
                _allowClose = true;
                Close();
            };
            flow.Controls.Add(_btnCancel);

            AcceptButton = _btnUninstall;
            CancelButton = _btnCancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private bool _allowClose;

        private void StartUninstall()
        {
            if (_working) return;
            if (MessageBox.Show(this, "确定要卸载 " + AppInfo.ProductName + " 吗？", AppInfo.ProductName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            _working = true;
            _allowClose = false;
            _btnUninstall.Enabled = false;
            _btnCancel.Enabled = false;
            _lblStatus.Text = "正在卸载…";
            _progress.Value = 0;

            UninstallOptions options = new UninstallOptions();
            options.InstallDir = _installDir;
            options.RemoveService = _serviceInstalled;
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
                            MessageBox.Show(this,
                                "卸载已完成，但存在以下提示：\r\n\r\n" + string.Join("\r\n", result.Warnings.ToArray()),
                                AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        _allowClose = true;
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
                        _lblStatus.ForeColor = Theme.Danger;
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

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (!_working)
                {
                    _allowClose = true;
                    Close();
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void SavePreview(string directory)
        {
            Directory.CreateDirectory(directory);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Show();
            Application.DoEvents();
            Refresh();
            using (Bitmap bitmap = new Bitmap(Width, Height))
            {
                DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                bitmap.Save(Path.Combine(directory, "uninstall.png"), ImageFormat.Png);
            }
            Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_working && !_allowClose)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
