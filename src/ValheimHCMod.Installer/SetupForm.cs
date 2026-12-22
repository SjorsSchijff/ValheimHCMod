using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using ValheimHCMod.Core;
using ValheimHCMod.Installer.Setup;

namespace ValheimHCMod.Installer
{
    /// <summary>Four pages: what gets installed, the server rules, the location, and the result.</summary>
    internal sealed class SetupForm : Form
    {
        private const int WelcomePage = 0;
        private const int RulesPage = 1;
        private const int LocationPage = 2;
        private const int ResultPage = 3;
        private const int TextWidth = 610;

        private static readonly Color Dark = Color.FromArgb(31, 41, 51);
        private static readonly Color Accent = Color.FromArgb(232, 155, 60);
        private static readonly Color Muted = Color.FromArgb(90, 99, 110);

        private readonly ModInstaller _installer;
        private readonly List<InstallTarget> _targets;
        private readonly Panel[] _pages = new Panel[4];
        private int _page;

        private readonly Label _title = new Label();
        private readonly Label _step = new Label();
        private readonly Button _back = new Button();
        private readonly Button _next = new Button();
        private readonly Button _cancel = new Button();
        private readonly Button _remove = new Button();

        private readonly CheckBox _acceptRules = new CheckBox();
        private readonly FlowLayoutPanel _targetList = new FlowLayoutPanel();
        private readonly Label _targetHint = new Label();
        private readonly TextBox _fileList = new TextBox();
        private readonly FlowLayoutPanel _resultPage = CreateTextPage();
        private readonly Button _openFolder = new Button();

        private InstallTarget? _selected;

        public SetupForm(ModInstaller installer, List<InstallTarget> targets, string? preselectedFolder)
        {
            _installer = installer;
            _targets = targets;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9.75f);
            Text = $"ValheimHCMod {OriginConstants.PluginVersion} Setup";
            ClientSize = new Size(680, 560);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);

            _pages[WelcomePage] = BuildWelcomePage();
            _pages[RulesPage] = BuildRulesPage();
            _pages[LocationPage] = BuildLocationPage();
            _pages[ResultPage] = BuildResultPage();
            foreach (Panel page in _pages)
            {
                page.Dock = DockStyle.Fill;
                page.Visible = false;
                Controls.Add(page);
            }

            // Docking works from the last control to the first, so the bars take their space before the pages.
            Controls.Add(BuildFooter());
            Controls.Add(BuildHeader());
            ResumeLayout(false);
            PerformLayout();

            InstallTarget? preselected = null;
            if (preselectedFolder != null)
            {
                preselected = SelectOrAdd(ValheimLocator.FromChosenFolder(preselectedFolder));
                _acceptRules.Checked = true;
            }
            else if (_targets.Count == 1)
            {
                preselected = _targets[0];
            }

            FillTargetList(preselected);
            ShowPage(preselectedFolder != null ? LocationPage : WelcomePage);
        }

        // ---- Pages ---------------------------------------------------------

        private Control BuildHeader()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Dark };
            _title.AutoSize = true;
            _title.Location = new Point(28, 16);
            _title.Font = new Font("Segoe UI Semibold", 16f);
            _title.ForeColor = Color.White;
            _step.AutoSize = true;
            _step.Location = new Point(31, 52);
            _step.ForeColor = Accent;
            header.Controls.Add(_title);
            header.Controls.Add(_step);
            return header;
        }

        private Control BuildFooter()
        {
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.FromArgb(243, 244, 246) };
            SetUpButton(_remove, "&Remove mod", new Point(28, 14), 130, OnRemove);
            SetUpButton(_back, "< &Back", new Point(322, 14), 100, (_, _) => ShowPage(_page - 1));
            SetUpButton(_next, "&Next >", new Point(430, 14), 110, OnNext);
            SetUpButton(_cancel, "Cancel", new Point(548, 14), 104, (_, _) => Close());
            footer.Controls.AddRange(new Control[] { _remove, _back, _next, _cancel });
            AcceptButton = _next;
            CancelButton = _cancel;
            return footer;
        }

        private static void SetUpButton(Button button, string text, Point location, int width, EventHandler onClick)
        {
            button.Text = text;
            button.Location = location;
            button.Size = new Size(width, 32);
            button.UseVisualStyleBackColor = true;
            button.Click += onClick;
        }

        private Panel BuildWelcomePage()
        {
            FlowLayoutPanel page = CreateTextPage();
            AddText(page, "This installs the mod you need to play on the hardcore server. Nothing is changed until you click Install.");

            AddHeading(page, "What gets installed");
            AddListItem(page, "•", $"ValheimHCMod {OriginConstants.PluginVersion}, the mod itself (one file)");
            AddListItem(page, "•", $"BepInEx {BepInExPack.PackVersion}, the mod loader Valheim needs. It is only installed if it's missing, incomplete or out of date.");

            AddHeading(page, "What the mod does");
            AddListItem(page, "•", "Marks the gear and food you make on the server, so the server knows it was made there");
            AddListItem(page, "•", "When you join, sends the server your items, skill levels and which worlds your character has visited, so it can check the rules");

            AddHeading(page, "What it doesn't do");
            AddListItem(page, "•", "It sends nothing to anyone except the Valheim server you join");
            AddListItem(page, "•", "It does nothing on servers that don't use it");

            var notices = new LinkLabel { Text = "Licences of the included software", AutoSize = true, Margin = new Padding(3, 14, 3, 0), LinkColor = Muted };
            notices.LinkClicked += (_, _) => ShowNotices();
            page.Controls.Add(notices);
            return page;
        }

        private Panel BuildRulesPage()
        {
            FlowLayoutPanel rules = CreateTextPage();
            rules.Dock = DockStyle.Fill;
            foreach (KeyValuePair<string, string> rule in RuleText.Parse(Program.ReadTextResource("RULES.txt")))
            {
                AddHeading(rules, rule.Key);
                AddText(rules, rule.Value);
            }

            _acceptRules.Text = "I have read the rules";
            _acceptRules.Dock = DockStyle.Bottom;
            _acceptRules.Height = 44;
            _acceptRules.Padding = new Padding(30, 0, 0, 0);
            _acceptRules.CheckedChanged += (_, _) => UpdateButtons();

            var page = new Panel();
            page.Controls.Add(rules);
            page.Controls.Add(_acceptRules);
            return page;
        }

        private Panel BuildLocationPage()
        {
            var page = new Panel();

            _targetHint.Location = new Point(28, 14);
            _targetHint.Size = new Size(500, 42);

            var browse = new Button();
            SetUpButton(browse, "Br&owse...", new Point(548, 16), 104, OnBrowse);

            _targetList.Location = new Point(28, 60);
            _targetList.Size = new Size(624, 172);
            _targetList.FlowDirection = FlowDirection.TopDown;
            _targetList.WrapContents = false;
            _targetList.AutoScroll = true;
            _targetList.BorderStyle = BorderStyle.FixedSingle;

            var filesLabel = new Label { Text = "What will happen", AutoSize = true, Location = new Point(25, 244), Font = new Font("Segoe UI Semibold", 10.5f) };

            _fileList.Location = new Point(28, 270);
            _fileList.Size = new Size(624, 134);
            _fileList.Multiline = true;
            _fileList.ReadOnly = true;
            _fileList.WordWrap = false;
            _fileList.ScrollBars = ScrollBars.Both;
            _fileList.BackColor = Color.White;
            _fileList.TabStop = false;

            page.Controls.AddRange(new Control[] { _targetHint, browse, _targetList, filesLabel, _fileList });
            return page;
        }

        private Panel BuildResultPage()
        {
            SetUpButton(_openFolder, "Open &folder", Point.Empty, 130, (_, _) => OpenFolder());
            _openFolder.Margin = new Padding(3, 18, 3, 3);
            _resultPage.Controls.Add(_openFolder);
            return _resultPage;
        }

        private static FlowLayoutPanel CreateTextPage()
        {
            return new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(25, 14, 10, 10)
            };
        }

        private static void AddHeading(Control page, string text)
        {
            page.Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(TextWidth, 0),
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", 10.5f),
                Margin = new Padding(3, 12, 3, 2)
            });
        }

        private static void AddText(Control page, string text)
        {
            page.Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(TextWidth, 0),
                UseMnemonic = false,
                Margin = new Padding(3, 2, 3, 3)
            });
        }

        private static void AddListItem(Control page, string marker, string text)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(3, 2, 3, 3) };
            row.Controls.Add(new Label { Text = marker, AutoSize = true, Margin = new Padding(0, 0, 4, 0) });
            row.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(TextWidth - 30, 0), UseMnemonic = false, Margin = Padding.Empty });
            page.Controls.Add(row);
        }

        // ---- Navigation ----------------------------------------------------

        private void ShowPage(int page)
        {
            _page = page;
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].Visible = i == page;

            string[] titles = { "Welcome", "Server rules", "Where to install", _title.Text };
            _title.Text = titles[page];
            _step.Text = page == ResultPage ? $"ValheimHCMod {OriginConstants.PluginVersion}" : $"Step {page + 1} of 3";
            UpdateButtons();
            ActiveControl = page == RulesPage ? _acceptRules : _next;
        }

        private void UpdateButtons()
        {
            bool done = _page == ResultPage;
            _back.Visible = !done && _page > WelcomePage;
            _cancel.Visible = !done;
            _next.Location = new Point(done ? _cancel.Right - _next.Width : _back.Right + (_cancel.Left - _back.Right - _next.Width) / 2, _next.Top);
            _next.Text = done ? "&Close" : _page == LocationPage ? (_selected?.IsModInstalled == true ? "Re&install" : "&Install") : "&Next >";
            _next.Enabled = _page switch
            {
                RulesPage => _acceptRules.Checked,
                LocationPage => _selected != null,
                _ => true
            };
            _remove.Visible = _page == LocationPage && _selected?.IsModInstalled == true;
        }

        private void OnNext(object? sender, EventArgs e)
        {
            if (_page == ResultPage)
                Close();
            else if (_page == LocationPage)
                Install();
            else
                ShowPage(_page + 1);
        }

        // ---- Location ------------------------------------------------------

        private InstallTarget? SelectOrAdd(InstallTarget? target)
        {
            if (target == null)
                return null;

            InstallTarget? known = _targets.FirstOrDefault(t => string.Equals(t.Folder, target.Folder, StringComparison.OrdinalIgnoreCase));
            if (known != null)
                return known;

            _targets.Add(target);
            return target;
        }

        private void FillTargetList(InstallTarget? selected)
        {
            foreach (Control old in _targetList.Controls.Cast<Control>().ToList())
                old.Dispose();

            _targetHint.Text = _targets.Count switch
            {
                0 => "Valheim wasn't found automatically. Click Browse and choose the folder that contains valheim.exe.",
                1 => "Valheim was found here. Use Browse if you play from a different folder.",
                _ => "Choose how you start Valheim. If you use a mod manager, choose the profile you play with."
            };

            foreach (InstallTarget target in _targets)
            {
                var option = new RadioButton
                {
                    Text = $"{target.Label}{(target.IsModInstalled ? "  (mod already installed)" : string.Empty)}\n{target.Folder}",
                    AutoSize = true,
                    UseMnemonic = false,
                    CheckAlign = ContentAlignment.TopLeft,
                    TextAlign = ContentAlignment.TopLeft,
                    Margin = new Padding(8, 8, 8, 2),
                    Tag = target
                };
                option.CheckedChanged += (_, _) =>
                {
                    if (option.Checked)
                        Select(target);
                };
                _targetList.Controls.Add(option);
                option.Checked = target == selected;
            }

            Select(selected);
        }

        private void Select(InstallTarget? target)
        {
            _selected = target;
            _fileList.Text = target == null ? "Choose a location first." : DescribeInstall(target);
            UpdateButtons();
        }

        private string DescribeInstall(InstallTarget target)
        {
            var lines = new List<string>();
            switch (target.BepInEx)
            {
                case BepInExState.Ready:
                    lines.Add("BepInEx is already installed and won't be changed.");
                    break;
                case BepInExState.Missing:
                    lines.Add($"BepInEx {BepInExPack.PackVersion} will be installed, because it's missing.");
                    break;
                case BepInExState.Incomplete:
                    lines.Add($"BepInEx {BepInExPack.PackVersion} will be installed, because files are missing. Your settings are kept.");
                    break;
                case BepInExState.Outdated when target.IsProfile:
                    lines.Add("BepInEx in this profile is out of date. Update it in your mod manager before you play.");
                    break;
                case BepInExState.Outdated:
                    lines.Add($"BepInEx will be updated to {BepInExPack.PackVersion}. Your settings and other mods are kept.");
                    break;
            }

            lines.Add($"ValheimHCMod {OriginConstants.PluginVersion} will be {(target.IsModInstalled ? "replaced" : "installed")}.");
            lines.Add(string.Empty);
            lines.Add("These files will be written:");
            lines.AddRange(_installer.GetFilesToWrite(target));
            return string.Join(Environment.NewLine, lines);
        }

        private void OnBrowse(object? sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose the folder that contains valheim.exe, or your mod manager's profile folder.",
                ShowNewFolderButton = false
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            InstallTarget? target = SelectOrAdd(ValheimLocator.FromChosenFolder(dialog.SelectedPath));
            if (target == null)
            {
                MessageBox.Show(this,
                    "Valheim isn't in that folder.\n\nIn Steam, right-click Valheim and choose Manage > Browse local files to see where it is. "
                    + "A mod manager profile needs BepInEx installed first.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            FillTargetList(target);
        }

        // ---- Actions -------------------------------------------------------

        private void Install()
        {
            InstallTarget target = _selected!;
            if (!Run(target, () => _installer.Install(target)))
                return;

            AddText(_resultPage, "The mod is installed.");
            AddHeading(_resultPage, "What to do now");
            AddListItem(_resultPage, "1.", target.IsProfile
                ? "Start Valheim from your mod manager, using this profile."
                : "Start Valheim from Steam like you normally do.");
            AddListItem(_resultPage, "2.", "A black text window may open next to the game. That's BepInEx. Leave it open while you play.");
            AddListItem(_resultPage, "3.", "Join the server with a new character.");
            AddHeading(_resultPage, "If the game says \"Incompatible version\"");
            AddText(_resultPage, "The mod probably isn't running. Run this installer again and check that you chose the place you start Valheim from.");
            AddHeading(_resultPage, "To remove the mod later");
            AddText(_resultPage, "Run this installer again and choose \"Remove mod\".");
            ShowResult("Ready to play", showFolder: true);
        }

        private void OnRemove(object? sender, EventArgs e)
        {
            InstallTarget target = _selected!;
            DialogResult answer = MessageBox.Show(this,
                $"This deletes:\n{target.ModPath}\n\nBepInEx, your settings and your characters are kept. You won't be able to join the hardcore server without the mod.\n\nRemove it?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes || !Run(target, () => _installer.Uninstall(target)))
                return;

            AddText(_resultPage, "ValheimHCMod has been removed.");
            AddText(_resultPage, "BepInEx and your settings are still there, because other mods may use them.");
            ShowResult("Mod removed", showFolder: false);
        }

        /// <summary>Runs a file operation; on failure explains it and stays on the page.</summary>
        private bool Run(InstallTarget target, Action action)
        {
            while (IsValheimRunning())
            {
                if (MessageBox.Show(this, "Valheim is running. Close it, then click Retry.", Text,
                        MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry)
                    return false;
            }

            Cursor = Cursors.WaitCursor;
            try
            {
                action();
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                Cursor = Cursors.Default;
                if (MessageBox.Show(this,
                        $"Windows didn't allow changes in this folder:\n{target.Folder}\n\n{ex.Message}\n\nTry again as administrator?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    RestartAsAdministrator(target);
                return false;
            }
            catch (IOException ex)
            {
                Cursor = Cursors.Default;
                MessageBox.Show(this,
                    $"It didn't finish:\n{ex.Message}\n\nClose Valheim and your mod manager, then try again. It's safe to run this again.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RestartAsAdministrator(InstallTarget target)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Assembly.GetExecutingAssembly().Location,
                    Arguments = $"{Program.TargetArgument} \"{target.Folder}\"",
                    UseShellExecute = true,
                    Verb = "runas"
                });
                Close();
            }
            catch (Win32Exception)
            {
                // The player declined the Windows prompt: stay on this page.
            }
        }

        private static bool IsValheimRunning()
        {
            return Process.GetProcessesByName("valheim").Length > 0
                || Process.GetProcessesByName("valheim_server").Length > 0;
        }

        private void ShowResult(string title, bool showFolder)
        {
            _title.Text = title;
            _openFolder.SendToBack(); // after the text that was just added
            _openFolder.Visible = showFolder;
            ShowPage(ResultPage);
        }

        private void OpenFolder()
        {
            try
            {
                Process.Start("explorer.exe", $"/select,\"{_selected!.ModPath}\"");
            }
            catch (Win32Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowNotices()
        {
            using var window = new Form
            {
                Text = "Licences of the included software",
                Font = Font,
                ClientSize = new Size(Width, Height * 3 / 4),
                StartPosition = FormStartPosition.CenterParent,
                ShowInTaskbar = false,
                MinimizeBox = false,
                Icon = Icon
            };
            var text = new TextBox
            {
                Text = Program.ReadTextResource("THIRD-PARTY-NOTICES.txt").Replace("\r\n", "\n").Replace("\n", Environment.NewLine),
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9f),
                BackColor = Color.White
            };
            text.Select(0, 0);
            window.Controls.Add(text);
            window.ShowDialog(this);
        }
    }
}
