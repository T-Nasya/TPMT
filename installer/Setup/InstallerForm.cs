using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal sealed class InstallerForm : Form
    {
        private readonly SetupLog _log;
        private readonly InstallOptions _options = new InstallOptions();
        private readonly List<Panel> _pages = new List<Panel>();

        private SidebarPanel _sidebar;
        private Panel _contentHost;
        private RoundedButton _btnNext;
        private RoundedButton _btnBack;
        private RoundedButton _btnCancel;
        private Label _lblFooterNote;

        private TextBox _txtPath;
        private CheckBox _chkDesktop;
        private CheckBox _chkService;
        private CheckBox _chkLaunch;
        private CheckBox _chkLicense;

        private AccentProgressBar _progress;
        private Label _lblStage;
        private TextBox _txtLog;
        private Label _lblInstalled;
        private Label _lblFinishPath;
        private Label _lblFinishService;
        private Label _lblFinishWarnings;
        private CheckBox _chkFinishLaunch;

        private int _step;
        private bool _installing;
        private bool _cancelRequested;
        private bool _failed;
        private bool _succeeded;
        private bool _launchAfter;
        private bool _removePartialOnCancel;
        private string _installedDir;

        public InstallerForm(SetupLog log)
        {
            _log = log;
            SuspendLayout();

            Text = AppInfo.ProductName + " " + AppInfo.Version + " · 安装程序";
            ClientSize = new Size(820, 580);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = Theme.UiFont(9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Icon = Branding.AppIcon();

            _sidebar = new SidebarPanel();

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Color.White;
            Controls.Add(right);
            Controls.Add(_sidebar);

            _contentHost = new Panel();
            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Color.White;
            _contentHost.Padding = new Padding(44, 32, 44, 10);
            right.Controls.Add(_contentHost);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 74;
            footer.BackColor = Color.White;
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            right.Controls.Add(footer);

            BuildFooter(footer);
            BuildWelcomePage();
            BuildLicensePage();
            BuildOptionsPage();
            BuildProgressPage();
            BuildFinishPage();

            _txtPath.Text = AppInfo.IsInstalled && !string.IsNullOrEmpty(AppInfo.InstalledDir)
                ? AppInfo.InstalledDir
                : AppInfo.DefaultInstallDir;

            _installedDir = AppInfo.InstalledDir;
            if (AppInfo.IsInstalled)
            {
                _lblInstalled.Text = "检测到已安装的 " + AppInfo.ProductName + " " + AppInfo.InstalledVersion +
                                    "，安装将覆盖升级并保留现有设置。";
                _lblInstalled.Visible = true;
            }

            AcceptButton = _btnNext;
            CancelButton = _btnCancel;
            Go(0);

            ResumeLayout(false);
            PerformLayout();
        }

        #region layout helpers

        private void BuildFooter(Panel footer)
        {
            _lblFooterNote = new Label();
            _lblFooterNote.Text = "© 2026 TPMT Project · MIT License";
            _lblFooterNote.Font = Theme.UiFont(8F);
            _lblFooterNote.ForeColor = Color.FromArgb(150, 157, 174);
            _lblFooterNote.AutoSize = true;
            _lblFooterNote.Location = new Point(44, 29);
            footer.Controls.Add(_lblFooterNote);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Right;
            flow.Width = 390;
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.WrapContents = false;
            flow.BackColor = Color.Transparent;
            flow.Padding = new Padding(0, 19, 40, 0);
            footer.Controls.Add(flow);

            _btnNext = new RoundedButton();
            _btnNext.Primary = true;
            _btnNext.Text = "下一步";
            _btnNext.Size = new Size(104, 36);
            _btnNext.Margin = new Padding(10, 0, 0, 0);
            _btnNext.Click += delegate { OnNext(); };
            flow.Controls.Add(_btnNext);

            _btnBack = new RoundedButton();
            _btnBack.Text = "上一步";
            _btnBack.Size = new Size(92, 36);
            _btnBack.Margin = new Padding(10, 0, 0, 0);
            _btnBack.Click += delegate { OnBack(); };
            flow.Controls.Add(_btnBack);

            _btnCancel = new RoundedButton();
            _btnCancel.Text = "取消";
            _btnCancel.Size = new Size(84, 36);
            _btnCancel.Margin = new Padding(10, 0, 0, 0);
            _btnCancel.Click += delegate { OnCancel(); };
            flow.Controls.Add(_btnCancel);
        }

        private Panel CreatePage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Color.White;
            page.Visible = false;
            _contentHost.Controls.Add(page);
            _pages.Add(page);
            return page;
        }

        private Label AddText(Control parent, string text, Font font, Color color, int x, int y, int maxWidth)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = true;
            label.MaximumSize = new Size(maxWidth, 0);
            label.Location = new Point(x, y);
            label.BackColor = parent.BackColor;
            parent.Controls.Add(label);
            return label;
        }

        private Label AddTitle(Control parent, string text)
        {
            return AddText(parent, text, Theme.UiFont(19F, FontStyle.Bold), Theme.Text, 0, 0, 492);
        }

        private Label AddSubtitle(Control parent, string text, int y)
        {
            return AddText(parent, text, Theme.UiFont(9.5F), Theme.Muted, 0, y, 492);
        }

        private void AddBullet(Control parent, int x, int y, string text)
        {
            Panel dot = new Panel();
            dot.Size = new Size(6, 6);
            dot.BackColor = Theme.Accent;
            dot.Location = new Point(x, y + 6);
            parent.Controls.Add(dot);

            AddText(parent, text, Theme.UiFont(9F), Theme.Text, x + 16, y, 430);
        }

        private CheckBox AddCheck(Control parent, string text, int x, int y, bool selected)
        {
            CheckBox box = new CheckBox();
            box.Text = text;
            box.Font = Theme.UiFont(9F);
            box.ForeColor = Theme.Text;
            box.AutoSize = true;
            box.Location = new Point(x, y);
            box.Checked = selected;
            box.BackColor = parent.BackColor;
            box.FlatStyle = FlatStyle.System;
            parent.Controls.Add(box);
            return box;
        }

        private void BuildWelcomePage()
        {
            Panel page = CreatePage();

            AddTitle(page, "欢迎使用 TPMT");
            AddSubtitle(page, AppInfo.ProductFullName + " · 版本 " + AppInfo.Version + " · Windows x64", 46);
            AddText(page, "以 TrustedInstaller、SYSTEM 或任意进程的身份运行程序，并精确管理文件与文件夹的访问权限。",
                Theme.UiFont(9.5F), Theme.Muted, 0, 82, 492);

            ContentCard card = new ContentCard();
            card.Location = new Point(0, 138);
            card.Size = new Size(492, 178);
            card.BackColor = Theme.Soft;
            page.Controls.Add(card);

            AddBullet(card, 20, 20, "一键以 TrustedInstaller / SYSTEM / 管理员身份启动程序");
            AddBullet(card, 20, 52, "文件与文件夹 DACL 精确授权、所有者接管与继承恢复");
            AddBullet(card, 20, 84, "LocalSystem 常驻代理服务，关闭界面后提权能力依然可用");
            AddBullet(card, 20, 116, "运行日志与令牌诊断，所有操作可追溯");
            AddText(card, "内置 .NET 8 运行时，无需另行安装。", Theme.UiFont(8F), Theme.Muted, 22, 148, 440);

            AddText(page, "安装过程需要管理员权限。点击「下一步」选择安装位置并开始安装。",
                Theme.UiFont(8.5F), Theme.Muted, 0, 338, 492);

            LinkLabel homepage = new LinkLabel();
            homepage.Text = "项目主页  " + AppInfo.Homepage;
            homepage.Font = Theme.UiFont(8.5F);
            homepage.LinkColor = Theme.Accent;
            homepage.ActiveLinkColor = Theme.AccentHover;
            homepage.AutoSize = true;
            homepage.Location = new Point(0, 366);
            homepage.LinkClicked += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo(AppInfo.Homepage) { UseShellExecute = true });
                }
                catch
                {
                }
            };
            page.Controls.Add(homepage);
        }

        private void BuildLicensePage()
        {
            Panel page = CreatePage();
            AddTitle(page, "许可协议");
            AddSubtitle(page, "TPMT 以 MIT 许可证开源发布。请阅读以下条款后继续。", 46);

            Panel box = new Panel();
            box.Location = new Point(0, 84);
            box.Size = new Size(492, 300);
            box.BackColor = Theme.Soft;
            box.Padding = new Padding(16, 14, 16, 14);
            page.Controls.Add(box);

            TextBox text = new TextBox();
            text.Dock = DockStyle.Fill;
            text.BorderStyle = BorderStyle.None;
            text.Multiline = true;
            text.ReadOnly = true;
            text.WordWrap = true;
            text.ScrollBars = ScrollBars.Vertical;
            text.BackColor = Theme.Soft;
            text.ForeColor = Color.FromArgb(56, 64, 84);
            text.Font = Theme.UiFont(8.5F);
            text.Text = LicenseText();
            box.Controls.Add(text);

            _chkLicense = AddCheck(page, "我已阅读并同意 MIT 许可证条款", 0, 400, true);
            _chkLicense.Font = Theme.UiFont(9F);
        }

        private static string LicenseText()
        {
            return "MIT License\r\n\r\n" +
                   "Copyright (c) 2026 TPMT Project\r\n\r\n" +
                   "Permission is hereby granted, free of charge, to any person obtaining a copy\r\n" +
                   "of this software and associated documentation files (the \"Software\"), to deal\r\n" +
                   "in the Software without restriction, including without limitation the rights\r\n" +
                   "to use, copy, modify, merge, publish, distribute, sublicense, and/or sell\r\n" +
                   "copies of the Software, and to permit persons to whom the Software is\r\n" +
                   "furnished to do so, subject to the following conditions:\r\n\r\n" +
                   "The above copyright notice and this permission notice shall be included in all\r\n" +
                   "copies or substantial portions of the Software.\r\n\r\n" +
                   "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\r\n" +
                   "IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\r\n" +
                   "FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\r\n" +
                   "AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\r\n" +
                   "LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\r\n" +
                   "OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\r\n" +
                   "SOFTWARE.\r\n\r\n" +
                   "────────────────────────────\r\n\r\n" +
                   "中文说明：你可以自由使用、修改和再分发本软件，但需保留版权声明与许可声明。\r\n" +
                   "本软件按“现状”提供，作者不对使用后果承担责任。TPMT 具有极高系统权限，\r\n" +
                   "请仅在你信任的环境中安装和使用。";
        }

        private void BuildOptionsPage()
        {
            Panel page = CreatePage();
            AddTitle(page, "安装选项");
            AddSubtitle(page, "选择 TPMT 的安装位置与附加组件。", 46);

            AddText(page, "安装位置", Theme.UiFont(9F, FontStyle.Bold), Theme.Text, 0, 88, 492);

            _txtPath = new TextBox();
            _txtPath.Location = new Point(0, 112);
            _txtPath.Size = new Size(392, 30);
            _txtPath.Font = Theme.UiFont(9.5F);
            _txtPath.BorderStyle = BorderStyle.FixedSingle;
            _txtPath.Multiline = true;
            _txtPath.WordWrap = false;
            _txtPath.Height = 30;
            page.Controls.Add(_txtPath);

            RoundedButton browse = new RoundedButton();
            browse.Text = "浏览…";
            browse.Size = new Size(84, 30);
            browse.Location = new Point(408, 111);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择 TPMT 安装位置";
                    dialog.ShowNewFolderButton = true;
                    string candidate = _txtPath.Text.Trim();
                    if (Directory.Exists(candidate)) dialog.SelectedPath = candidate;
                    if (dialog.ShowDialog(this) == DialogResult.OK) _txtPath.Text = dialog.SelectedPath;
                }
            };
            page.Controls.Add(browse);

            _chkDesktop = AddCheck(page, "创建桌面快捷方式", 0, 162, true);
            _chkService = AddCheck(page, "安装 LocalSystem 常驻代理服务（推荐）", 0, 194, true);
            AddText(page, "服务用于以 SYSTEM / TrustedInstaller 身份启动程序；也可在首次运行时安装。",
                Theme.UiFont(8F), Theme.Muted, 22, 220, 450);
            _chkLaunch = AddCheck(page, "安装完成后启动 TPMT", 0, 250, true);

            _lblInstalled = AddText(page, "", Theme.UiFont(8.5F), Color.FromArgb(196, 112, 24), 0, 292, 492);
            _lblInstalled.Visible = false;

            ContentCard card = new ContentCard();
            card.Location = new Point(0, 326);
            card.Size = new Size(492, 96);
            card.BackColor = Theme.Soft;
            page.Controls.Add(card);

            AddText(card, "安装程序将写入程序文件、开始菜单快捷方式与卸载信息。", Theme.UiFont(8.8F),
                Theme.Text, 22, 20, 448);
            AddText(card, "所需磁盘空间约 160 MB · 默认位置 " + AppInfo.DefaultInstallDir,
                Theme.UiFont(8F), Theme.Muted, 22, 46, 448);
            AddText(card, "卸载时可选择保留运行日志与个人设置。", Theme.UiFont(8F), Theme.Muted, 22, 66, 448);
        }

        private void BuildProgressPage()
        {
            Panel page = CreatePage();
            AddTitle(page, "正在安装");
            _lblStage = AddText(page, "准备中…", Theme.UiFont(9.5F), Theme.Muted, 0, 46, 492);

            _progress = new AccentProgressBar();
            _progress.Location = new Point(0, 76);
            _progress.Size = new Size(492, 8);
            page.Controls.Add(_progress);

            Panel box = new Panel();
            box.Location = new Point(0, 100);
            box.Size = new Size(492, 340);
            box.BackColor = Theme.Soft;
            box.Padding = new Padding(14, 12, 14, 12);
            page.Controls.Add(box);

            _txtLog = new TextBox();
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = Theme.Soft;
            _txtLog.ForeColor = Color.FromArgb(72, 80, 100);
            _txtLog.Font = Theme.UiFont(8.5F);
            box.Controls.Add(_txtLog);
        }

        private void BuildFinishPage()
        {
            Panel page = CreatePage();

            SuccessMark mark = new SuccessMark();
            mark.Location = new Point(0, 4);
            page.Controls.Add(mark);

            Label title = new Label();
            title.Text = "安装完成";
            title.Font = Theme.UiFont(19F, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Location = new Point(72, 14);
            title.BackColor = Color.White;
            page.Controls.Add(title);

            AddText(page, "TPMT 已成功安装到本机，可以从开始菜单或桌面快捷方式启动。",
                Theme.UiFont(9.5F), Theme.Muted, 0, 76, 492);

            ContentCard card = new ContentCard();
            card.Location = new Point(0, 126);
            card.Size = new Size(492, 148);
            card.BackColor = Theme.Soft;
            page.Controls.Add(card);

            _lblFinishPath = AddText(card, "安装目录：" + AppInfo.DefaultInstallDir,
                Theme.UiFont(8.8F), Theme.Text, 22, 18, 448);
            _lblFinishService = AddText(card, "常驻代理服务：安装完成后显示状态",
                Theme.UiFont(8.8F), Theme.Text, 22, 46, 448);
            _lblFinishWarnings = AddText(card, "", Theme.UiFont(8.5F), Color.FromArgb(196, 112, 24), 22, 74, 448);
            AddText(card, "提示：首次启动时，如选择未安装代理服务，TPMT 会再次询问。",
                Theme.UiFont(8F), Theme.Muted, 22, 108, 448);

            _chkFinishLaunch = AddCheck(page, "立即启动 TPMT", 0, 298, true);
            _chkFinishLaunch.Checked = true;

            AddText(page, "你可以稍后在「设置 → 应用」或开始菜单中卸载 TPMT。",
                Theme.UiFont(8.5F), Theme.Muted, 0, 334, 492);

            LinkLabel homepage = new LinkLabel();
            homepage.Text = "查看项目主页与使用文档";
            homepage.Font = Theme.UiFont(8.5F);
            homepage.LinkColor = Theme.Accent;
            homepage.ActiveLinkColor = Theme.AccentHover;
            homepage.AutoSize = true;
            homepage.Location = new Point(0, 362);
            homepage.LinkClicked += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo(AppInfo.Homepage) { UseShellExecute = true });
                }
                catch
                {
                }
            };
            page.Controls.Add(homepage);
        }

        #endregion

        #region navigation

        private void Go(int step)
        {
            _step = step;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = i == step;
                if (i == step) _pages[i].BringToFront();
            }
            _sidebar.StepIndex = step;
            UpdateButtons();
            if (step == 2 && _txtPath != null) _txtPath.Focus();
        }

        private void UpdateButtons()
        {
            if (_step == 0)
            {
                _btnBack.Visible = false;
                _btnNext.Visible = true;
                _btnNext.Enabled = true;
                _btnNext.Text = "下一步";
                _btnCancel.Visible = true;
                _btnCancel.Text = "取消";
            }
            else if (_step == 1)
            {
                _btnBack.Visible = true;
                _btnNext.Visible = true;
                _btnNext.Enabled = true;
                _btnNext.Text = "下一步";
                _btnCancel.Visible = true;
                _btnCancel.Text = "取消";
            }
            else if (_step == 2)
            {
                _btnBack.Visible = true;
                _btnNext.Visible = true;
                _btnNext.Enabled = true;
                _btnNext.Text = "安装";
                _btnCancel.Visible = true;
                _btnCancel.Text = "取消";
            }
            else if (_step == 3)
            {
                _btnBack.Visible = false;
                _btnNext.Visible = _failed;
                _btnNext.Enabled = _failed;
                _btnNext.Text = "重试";
                _btnCancel.Visible = true;
                _btnCancel.Enabled = !_failed;
                _btnCancel.Text = _installing ? "取消安装" : "关闭";
            }
            else
            {
                _btnBack.Visible = false;
                _btnNext.Visible = true;
                _btnNext.Enabled = true;
                _btnNext.Text = "完成";
                _btnCancel.Visible = false;
            }
        }

        private void OnBack()
        {
            if (_step == 1) Go(0);
            else if (_step == 2) Go(1);
        }

        private void OnNext()
        {
            if (_installing) return;

            if (_step == 0)
            {
                Go(1);
            }
            else if (_step == 1)
            {
                if (_chkLicense != null && !_chkLicense.Checked)
                {
                    MessageBox.Show(this, "请先阅读并同意 MIT 许可证条款。", AppInfo.ProductName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Go(2);
            }
            else if (_step == 2)
            {
                StartInstall();
            }
            else if (_step == 3 && _failed)
            {
                StartInstall();
            }
            else if (_step == 4)
            {
                FinishAndClose();
            }
        }

        private void OnCancel()
        {
            if (_installing)
            {
                if (MessageBox.Show(this, "确定要取消安装吗？已释放的文件将被清理。", AppInfo.ProductName,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    _cancelRequested = true;
                    _lblStage.Text = "正在取消…";
                    _btnCancel.Enabled = false;
                }
                return;
            }

            if (_step == 4)
            {
                FinishAndClose();
            }
            else if (MessageBox.Show(this, "确定要退出安装程序吗？", AppInfo.ProductName,
                         MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        private void FinishAndClose()
        {
            _launchAfter = _succeeded && _chkFinishLaunch != null && _chkFinishLaunch.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        #endregion

        #region install

        private void StartInstall()
        {
            string error;
            string dir = FsUtil.ValidateTarget(_txtPath.Text, out error);
            if (dir == null)
            {
                MessageBox.Show(this, error, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _txtPath.Text = dir;

            try
            {
                if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0 &&
                    !File.Exists(Path.Combine(dir, AppInfo.MainExe)))
                {
                    if (MessageBox.Show(this, "目标目录不是空的，安装程序将继续向其中写入文件。是否继续？",
                            AppInfo.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法访问安装目录：" + ex.Message, AppInfo.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Process[] running = Process.GetProcessesByName("TPMT");
            if (running.Length > 0)
            {
                foreach (Process process in running) process.Dispose();
                if (MessageBox.Show(this, "TPMT 正在运行，安装程序需要先关闭它。是否继续？", AppInfo.ProductName,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }
            }

            try
            {
                _removePartialOnCancel = !Directory.Exists(dir) || Directory.GetFileSystemEntries(dir).Length == 0;
            }
            catch
            {
                _removePartialOnCancel = false;
            }

            _options.InstallDir = dir;
            _options.DesktopShortcut = _chkDesktop.Checked;
            _options.InstallService = _chkService.Checked;
            _options.LaunchAfter = _chkLaunch.Checked;

            _installing = true;
            _cancelRequested = false;
            _failed = false;
            _succeeded = false;
            _txtLog.Clear();
            _progress.Value = 0;
            _lblStage.Text = "准备中…";
            Go(3);
            AppendLog("开始安装 " + AppInfo.ProductName + " " + AppInfo.Version);
            AppendLog("目标目录：" + dir);

            Thread thread = new Thread(RunInstall);
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private void RunInstall()
        {
            try
            {
                InstallResult result = InstallEngine.Install(_options, _log, OnProgress,
                    delegate { return _cancelRequested; });

                Ui(delegate
                {
                    _installing = false;
                    _succeeded = true;
                    _result = result;
                    _progress.Value = 100;
                    _lblStage.Text = "安装完成";
                    AppendLog("安装完成，共 " + result.Files + " 个文件。");
                    foreach (string warning in result.Warnings) AppendLog("警告：" + warning);
                    PopulateFinish(result);
                    Go(4);
                });
            }
            catch (OperationCanceledException)
            {
                _log.Write("用户取消了安装。");
                Ui(delegate
                {
                    _installing = false;
                    _cancelRequested = false;
                    AppendLog("安装已取消。");
                    try
                    {
                        if (_removePartialOnCancel && Directory.Exists(_options.InstallDir))
                        {
                            Directory.Delete(_options.InstallDir, true);
                        }
                    }
                    catch
                    {
                    }
                    MessageBox.Show(this, "安装已取消。", AppInfo.ProductName, MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    DialogResult = DialogResult.Cancel;
                    Close();
                });
            }
            catch (Exception ex)
            {
                _log.Write("安装失败：" + ex);
                Ui(delegate
                {
                    _installing = false;
                    _failed = true;
                    _lblStage.Text = "安装失败";
                    AppendLog("错误：" + ex.Message);
                    UpdateButtons();
                    MessageBox.Show(this, "安装失败：\r\n" + ex.Message + "\r\n\r\n日志：\r\n" + _log.FilePath,
                        AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                });
            }
        }

        private InstallResult _result;

        private void OnProgress(int percent, string message)
        {
            Ui(delegate
            {
                _progress.Value = percent;
                _lblStage.Text = message;
                AppendLog(message);
            });
        }

        private void PopulateFinish(InstallResult result)
        {
            _lblFinishPath.Text = "安装目录：" + result.InstallDir;
            bool serviceInstalled = ServiceHelper.Exists();
            _lblFinishService.Text = "常驻代理服务：" + (serviceInstalled ? "已安装并运行" : "未安装（可稍后在设置中安装）");

            if (result.Warnings.Count > 0)
            {
                _lblFinishWarnings.Text = "注意：" + result.Warnings[0] +
                                          (result.Warnings.Count > 1 ? "（另有 " + (result.Warnings.Count - 1) + " 条警告）" : "");
                _lblFinishWarnings.Visible = true;
            }
            else
            {
                _lblFinishWarnings.Visible = false;
            }

            _chkFinishLaunch.Checked = _options.LaunchAfter;
        }

        private void AppendLog(string message)
        {
            if (_txtLog == null) return;
            _txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + "\r\n");
        }

        private void Ui(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }

        #endregion

        public void SavePreview(string directory)
        {
            Directory.CreateDirectory(directory);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Show();
            Application.DoEvents();

            for (int i = 0; i < _pages.Count; i++)
            {
                Go(i);
                Application.DoEvents();
                Refresh();
                using (Bitmap bitmap = new Bitmap(ClientSize.Width, ClientSize.Height))
                {
                    DrawToBitmap(bitmap, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                    bitmap.Save(Path.Combine(directory, "step-" + i + ".png"), ImageFormat.Png);
                }
            }

            Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing)
            {
                e.Cancel = true;
                MessageBox.Show(this, "安装正在进行，请等待完成或点击「取消安装」。", AppInfo.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_succeeded && _chkFinishLaunch != null) _launchAfter = _chkFinishLaunch.Checked;

            base.OnFormClosing(e);

            if (_launchAfter && !string.IsNullOrEmpty(_options.InstallDir))
            {
                try
                {
                    string exe = Path.Combine(_options.InstallDir, AppInfo.MainExe);
                    if (File.Exists(exe))
                    {
                        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = _options.InstallDir, UseShellExecute = true });
                    }
                }
                catch (Exception ex)
                {
                    _log.Write("启动 TPMT 失败：" + ex.Message);
                }
            }
        }
    }
}
