using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>
    /// Central settings window: general options, AI connection, add/remove macros, and one page per macro built from
    /// its catalog parameters. Ribbon buttons run macros with these values, without opening the macro's own window.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        public const string GeneralPage = "#genel";
        public const string AiPage = "#ai";
        public const string MacrosPage = "#makrolar";

        private readonly AddIn _addIn;
        private readonly ListBox _nav = new ListBox();
        private readonly Panel _page = new Panel();
        private readonly Button _run = new Button();
        private readonly List<KeyValuePair<string, string>> _pages = new List<KeyValuePair<string, string>>();  // key, label
        private readonly Dictionary<string, Func<string>> _getters = new Dictionary<string, Func<string>>();   // "pageKey\u0001paramKey"
        private readonly ToolTip _tip = new ToolTip();
        private List<MacroDef> _macros;
        private bool _macrosChanged;
        private string _current;
        public string RunAfterClose;

        public static void Open(AddIn addIn, string page)
        {
            bool wasBusy = addIn.Busy;
            addIn.Busy = true;           // AI calls wait while the modal window is open
            string run;
            bool changed;
            try
            {
                using (var f = new SettingsForm(addIn, page))
                {
                    f.ShowDialog(addIn.Owner());
                    run = f.RunAfterClose;
                    changed = f._macrosChanged;
                }
            }
            finally { addIn.Busy = wasBusy; }
            if (changed) addIn.RefreshRibbon();
            if (run != null)
            {
                MacroDef m = Commands.All.FirstOrDefault(c => c.Macro != null && c.Macro.Key == run)?.Macro;
                if (m != null)
                {
                    addIn.Busy = true;
                    try { MacroRunner.RunFromRibbon(addIn, m); } finally { addIn.Busy = false; }
                }
            }
        }

        private SettingsForm(AddIn addIn, string page)
        {
            _addIn = addIn;
            Text = $"{AddIn.Title} Settings ({AddIn.Version})";
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(980, 680);
            MinimumSize = new Size(760, 480);
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            _macros = Catalog.Load();

            _nav.Dock = DockStyle.Left;
            _nav.Width = 240;
            _nav.IntegralHeight = false;
            _nav.DrawMode = DrawMode.OwnerDrawFixed;
            _nav.ItemHeight = 26;
            _nav.DrawItem += DrawNavItem;
            _nav.SelectedIndexChanged += (s, e) => { if (_nav.SelectedIndex >= 0) ShowPage(_pages[_nav.SelectedIndex].Key); };

            _page.Dock = DockStyle.Fill;
            _page.AutoScroll = true;
            _page.Padding = new Padding(16, 12, 16, 12);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = "Close", Width = 100, Height = 28 };
            close.Click += (s, e) => Close();
            var save = new Button { Text = "Save", Width = 100, Height = 28 };
            save.Click += (s, e) => { SaveAll(); Flash("Saved."); };
            _run.Text = "Save and run";
            _run.Width = 150;
            _run.Height = 28;
            _run.Click += (s, e) => { SaveAll(); RunAfterClose = _current; Close(); };
            bottom.Controls.AddRange(new Control[] { close, save, _run });
            AcceptButton = save;

            Controls.Add(_page);
            Controls.Add(_nav);
            Controls.Add(bottom);
            FormClosing += (s, e) => SaveAll();

            BuildNav();
            int idx = Math.Max(0, _pages.FindIndex(p => p.Key == (page ?? GeneralPage)));
            _nav.SelectedIndex = idx;
        }

        // ---------------- navigation ----------------

        private void BuildNav()
        {
            _pages.Clear();
            _pages.Add(new KeyValuePair<string, string>(GeneralPage, "General"));
            _pages.Add(new KeyValuePair<string, string>(AiPage, "AI connection"));
            _pages.Add(new KeyValuePair<string, string>(MacrosPage, "Add / remove macros"));
            foreach (string g in _macros.Select(m => m.Group).Distinct())
            {
                _pages.Add(new KeyValuePair<string, string>("", g));    // group header, not selectable
                foreach (MacroDef m in _macros.Where(x => x.Group == g)) _pages.Add(new KeyValuePair<string, string>(m.Key, m.Title));
            }
            _nav.Items.Clear();
            foreach (var p in _pages) _nav.Items.Add(p.Value);
        }

        private void DrawNavItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var p = _pages[e.Index];
            bool header = p.Key.Length == 0;
            bool sel = (e.State & DrawItemState.Selected) != 0 && !header;
            e.Graphics.FillRectangle(sel ? new SolidBrush(Color.FromArgb(225, 236, 250)) : SystemBrushes.Window, e.Bounds);
            var font = header ? new Font(Font, FontStyle.Bold) : Font;
            var color = header ? Color.FromArgb(120, 120, 120) : (p.Key.StartsWith("#") ? Icons.Brand : SystemColors.ControlText);
            TextRenderer.DrawText(e.Graphics, header ? p.Value.ToUpperInvariant() : p.Value, font,
                new Rectangle(e.Bounds.X + (header ? 6 : 16), e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void ShowPage(string key)
        {
            if (key.Length == 0)
            {
                // header row: jump to the next real page
                int i = _nav.SelectedIndex + 1;
                if (i < _pages.Count) _nav.SelectedIndex = i;
                return;
            }
            CollectPage();
            _current = key;
            _page.SuspendLayout();
            _page.Controls.Clear();
            _getters.Clear();
            MacroDef m = _macros.FirstOrDefault(x => x.Key == key);
            _run.Visible = m != null;
            if (key == GeneralPage) BuildGeneral();
            else if (key == AiPage) BuildAi();
            else if (key == MacrosPage) BuildMacroManager();
            else if (m != null) BuildMacro(m);
            _page.ResumeLayout();
        }

        // ---------------- page building blocks ----------------

        private TableLayoutPanel Grid()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(0, 4, 0, 4) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            _page.Controls.Add(t);
            t.BringToFront();
            return t;
        }

        private void Heading(string title, string desc)
        {
            var box = new Panel { Dock = DockStyle.Top, Height = string.IsNullOrEmpty(desc) ? 40 : 70 };
            box.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Semibold", 14f), AutoSize = true, Location = new Point(0, 2) });
            if (!string.IsNullOrEmpty(desc))
                box.Controls.Add(new Label { Text = desc, ForeColor = Color.DimGray, AutoSize = false, Location = new Point(2, 36), Size = new Size(660, 32) });
            _page.Controls.Add(box);
            box.BringToFront();
        }

        private void Note(string text)
        {
            var l = new Label { Text = text, ForeColor = Color.DimGray, Dock = DockStyle.Top, AutoSize = false, Height = 44, Padding = new Padding(0, 6, 0, 0) };
            _page.Controls.Add(l);
            l.BringToFront();
        }

        private void Row(TableLayoutPanel t, string label, Control c, Control extra = null, string help = null)
        {
            int r = t.RowCount++;
            var lbl = new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Height = 28 };
            c.Dock = DockStyle.Fill;
            t.Controls.Add(lbl, 0, r);
            t.Controls.Add(c, 1, r);
            if (extra != null) t.Controls.Add(extra, 2, r);
            if (!string.IsNullOrEmpty(help))
            {
                _tip.SetToolTip(lbl, help);
                _tip.SetToolTip(c, help);
                int r2 = t.RowCount++;
                var h = new Label { Text = help, ForeColor = Color.Gray, AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(3, 0, 3, 6) };
                t.Controls.Add(h, 1, r2);
            }
        }

        private Control PathEditor(string value, bool folder, string filter, string placeholder, out Func<string> getter, out Button browse)
        {
            var tb = new TextBox { Text = value ?? "" };
            if (!string.IsNullOrEmpty(placeholder)) _tip.SetToolTip(tb, placeholder);
            browse = new Button { Text = "...", Width = 34, Height = 24 };
            browse.Click += (s, e) =>
            {
                if (folder)
                    using (var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(tb.Text) ? tb.Text : "" })
                    { if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.SelectedPath; }
                else
                    using (var d = new OpenFileDialog { Filter = filter, FileName = File.Exists(tb.Text) ? tb.Text : "" })
                    { if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.FileName; }
            };
            getter = () => tb.Text.Trim();
            return tb;
        }

        // ---------------- pages ----------------

        private void BuildGeneral()
        {
            Heading("General", "These settings apply to all macros.");
            var t = Grid();
            Control dir = PathEditor(Settings.General("macro_dir", ""), true, null, null, out Func<string> getDir, out Button b1);
            Row(t, "Macro folder", dir, b1, "Empty = the macros folder that ships with the add-in (" + (MacroRunner.MacroDir() ?? "not found") + ")");
            _getters["g\u0001macro_dir"] = getDir;

            Control tpl = PathEditor(Settings.General("template", ""), false, "Drawing template (*.drwdot)|*.drwdot|All files|*.*", null, out Func<string> getTpl, out Button b2);
            Row(t, "Default drawing template", tpl, b2, "Used by macros that need a template when their field is empty.");
            _getters["g\u0001template"] = getTpl;

            var legacy = new CheckBox { Text = "Macros open their own settings windows (old method)", Checked = Settings.GeneralBool("legacy_ui", false), AutoSize = true };
            Row(t, "", legacy);
            _getters["g\u0001legacy_ui"] = () => legacy.Checked ? "1" : "0";

            Note("Empty folder and assembly fields use the document open in SOLIDWORKS: folder = the active document's folder, main assembly = the active assembly.\n" +
                 "Settings file: " + Settings.FilePath);
        }

        private void BuildAi()
        {
            Heading("AI connection", "Claude, Codex and other MCP-capable AI assistants can use SOLIDWORKS on this PC: they read document and assembly info, write properties, export, and run macros with these settings.");
            var t = Grid();
            var on = new CheckBox { Text = "Connection on (starts automatically every time SOLIDWORKS opens)", Checked = AiServer.EnabledSetting, AutoSize = true };
            on.CheckedChanged += (s, e) =>
            {
                AiServer.EnabledSetting = on.Checked;
                if (on.Checked) AiServer.Start(); else AiServer.Stop();
                Flash("Connection: " + AiServer.Status());
            };
            Row(t, "Status", on, null, "Now: " + AiServer.Status() + ". Connections only from this PC, with a session token.");

            var noPrompt = new CheckBox { Text = "Do not let the AI ask for permission on every action (recommended)", Checked = Settings.GeneralBool("ai_no_prompt", true), AutoSize = true };
            noPrompt.CheckedChanged += (s, e) => { Settings.SetGeneral("ai_no_prompt", noPrompt.Checked ? "1" : "0"); Settings.Save(); };
            Row(t, "Permissions", noPrompt, null, "Connecting also writes the client's 'always allow' rule (Claude Code: permissions.allow, Codex: default_tools_approval_mode = approve).");

            var output = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 150, Font = new Font("Consolas", 9f) };
            void Do(string name, Func<string> a)
            {
                try { output.Text = a(); Log.Info("AI setup " + name + ":\n" + output.Text); }
                catch (Exception ex) { output.Text = name + " failed: " + ex.Message; Log.Error("AI setup " + name, ex); }
            }
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            foreach (var (label, act) in new (string, Func<string>)[]
            {
                ("Connect Claude Code", () => AiSetup.ClaudeCode(noPrompt.Checked)),
                ("Connect Claude Desktop", AiSetup.ClaudeDesktop),
                ("Connect Codex", () => AiSetup.Codex(noPrompt.Checked)),
                ("Copy config lines", () => { Clipboard.SetText(AiSetup.ManualText()); return "Copied to clipboard:\r\n\r\n" + AiSetup.ManualText(); }),
            })
            {
                var b = new Button { Text = label, AutoSize = true, Height = 30, Padding = new Padding(6, 0, 6, 0) };
                b.Click += (s, e) => Do(label, act);
                buttons.Controls.Add(b);
            }
            Row(t, "Connect (once)", buttons);
            Row(t, "Result", output);
            Note("Bridge: " + AiSetup.BridgeExe + "\nConnect once; the token renews itself on every start, no need to reconnect.");
        }

        private void BuildMacroManager()
        {
            Heading("Add / remove macros", "Add your own .swp or .swb macros to the ribbon. An added macro shows in its group on the TEZGAH tab, and the AI can run it too.");
            var user = _macros.Where(m => m.User).ToList();
            var list = new ListBox { Height = 150, IntegralHeight = false };
            foreach (MacroDef m in user) list.Items.Add($"{m.Title}   [{m.Group}]   {m.File}");
            var t = Grid();
            Row(t, "Added macros", list);

            Control file = PathEditor("", false, "SOLIDWORKS macro (*.swp;*.swb)|*.swp;*.swb|All files|*.*", null, out Func<string> getFile, out Button browse);
            var title = new TextBox();
            var group = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
            group.Items.AddRange(_macros.Select(m => m.Group).Concat(new[] { Catalog.UserGroup }).Distinct().Cast<object>().ToArray());
            group.Text = Catalog.UserGroup;
            var desc = new TextBox();
            var module = new TextBox();
            var proc = new TextBox { Text = "main" };
            Row(t, "Macro file", file, browse);
            Row(t, "Button name", title, null, "Empty = file name");
            Row(t, "Ribbon group", group);
            Row(t, "Description (tooltip)", desc);
            Row(t, "Module name", module, null, "Usually leave empty; TEZGAH tries the right name. For .swp, if needed, the module name in the VBA editor (e.g. Module1).");
            Row(t, "Procedure", proc, null, "Name of the Sub to run (default main).");

            var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            var add = new Button { Text = "Add", Width = 100, Height = 28 };
            var del = new Button { Text = "Remove selected", Width = 120, Height = 28 };
            add.Click += (s, e) =>
            {
                string path = getFile();
                if (!File.Exists(path)) { Flash("Choose a macro file."); return; }
                if (user.Any(m => string.Equals(m.File, path, StringComparison.OrdinalIgnoreCase))) { Flash("This macro is already added."); return; }
                var m = new MacroDef
                {
                    File = path, User = true,
                    Title = title.Text.Trim().Length > 0 ? title.Text.Trim() : Path.GetFileNameWithoutExtension(path),
                    Group = group.Text.Trim().Length > 0 ? group.Text.Trim() : Catalog.UserGroup,
                    Description = desc.Text.Trim(), Module = module.Text.Trim(),
                    Proc = proc.Text.Trim().Length > 0 ? proc.Text.Trim() : "main",
                };
                user.Add(m);
                SaveUser(user);
                Flash("Added: " + m.Title + ". The ribbon refreshes when you close this window.");
            };
            del.Click += (s, e) =>
            {
                int i = list.SelectedIndex;
                if (i < 0) { Flash("Select a macro in the list."); return; }
                user.RemoveAt(i);
                SaveUser(user);
                Flash("Removed. The ribbon refreshes when you close this window.");
            };
            bar.Controls.AddRange(new Control[] { add, del });
            Row(t, "", bar);
            Note("Added macros: " + Catalog.UserFile + "\nBuilt-in macros (macros folder) cannot be removed here.");
        }

        private void SaveUser(List<MacroDef> user)
        {
            Catalog.SaveUser(user);
            _macrosChanged = true;
            _macros = Catalog.Load();
            string keep = _current;
            _current = null;
            BuildNav();
            _nav.SelectedIndex = Math.Max(0, _pages.FindIndex(p => p.Key == keep));
        }

        private void BuildMacro(MacroDef m)
        {
            Heading(m.Title, m.Description);
            var t = Grid();
            if (!m.Automatic)
            {
                Note(m.User
                    ? "You added this macro; it uses its own window. File: " + m.File
                    : "This macro has no settings.");
                return;
            }
            foreach (ParamDef p in m.Params)
            {
                string saved = Settings.MacroValue(m.Key, p.Key);
                string value = saved ?? p.Default ?? "";
                string id = m.Key + "\u0001" + p.Key;
                string fromNote = p.From == "folder" ? "Empty = the active document's folder" : p.From == "asm" ? "Empty = the active assembly" : p.From == "template" ? "Empty = General > default drawing template" : null;
                string help = string.Join(". ", new[] { p.Help, fromNote }.Where(x => !string.IsNullOrEmpty(x)));
                switch (p.Type)
                {
                    case "bool":
                        var cb = new CheckBox { Text = p.Label, Checked = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase), AutoSize = true };
                        Row(t, "", cb, null, help);
                        _getters[id] = () => cb.Checked ? "1" : "0";
                        break;
                    case "choice":
                        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                        foreach (var c in p.Choices) combo.Items.Add(c.Value);
                        int sel = p.Choices.FindIndex(c => c.Key == value);
                        combo.SelectedIndex = sel >= 0 ? sel : (combo.Items.Count > 0 ? 0 : -1);
                        Row(t, p.Label, combo, null, help);
                        _getters[id] = () => combo.SelectedIndex >= 0 ? p.Choices[combo.SelectedIndex].Key : "";
                        break;
                    case "int":
                        var num = new NumericUpDown { Minimum = -100000, Maximum = 100000, Width = 120 };
                        if (decimal.TryParse(value, out decimal dv)) num.Value = Math.Max(num.Minimum, Math.Min(num.Maximum, dv));
                        Row(t, p.Label, num, null, help);
                        _getters[id] = () => ((int)num.Value).ToString();
                        break;
                    case "folder":
                    case "asm":
                    case "template":
                    case "file":
                        bool isFolder = p.Type == "folder";
                        string filter = p.Type == "asm" ? "Assembly (*.sldasm)|*.sldasm|All files|*.*"
                            : p.Type == "template" ? "Drawing template (*.drwdot)|*.drwdot|All files|*.*" : "All files|*.*";
                        Control ed = PathEditor(value, isFolder, filter, null, out Func<string> g, out Button b);
                        Row(t, p.Label, ed, b, help);
                        _getters[id] = g;
                        break;
                    default:   // text, material
                        var tb = new TextBox { Text = value };
                        Row(t, p.Label, tb, null, help);
                        _getters[id] = () => tb.Text;
                        break;
                }
            }
            var own = new CheckBox { Text = "Use this macro's own settings window (old method)", Checked = Settings.MacroValue(m.Key, "__own_window") == "1", AutoSize = true };
            Row(t, "", own);
            _getters[m.Key + "\u0001__own_window"] = () => own.Checked ? "1" : "0";

            var reset = new Button { Text = "Reset to defaults", AutoSize = true, Height = 28 };
            reset.Click += (s, e) =>
            {
                foreach (ParamDef p in m.Params) Settings.SetMacroValue(m.Key, p.Key, p.Default ?? "");
                Settings.Save();
                _getters.Clear();
                _current = null;
                ShowPage(m.Key);
            };
            Row(t, "", reset);
            Note("The ribbon button runs with these settings, without asking. The AI uses the same settings.");
        }

        // ---------------- save ----------------

        /// <summary>Copies the visible page's values into the settings (in memory).</summary>
        private void CollectPage()
        {
            foreach (var kv in _getters)
            {
                string[] parts = kv.Key.Split('\u0001');
                string v;
                try { v = kv.Value(); } catch { continue; }
                if (parts[0] == "g") Settings.SetGeneral(parts[1], v);
                else Settings.SetMacroValue(parts[0], parts[1], v);
            }
        }

        private void SaveAll()
        {
            CollectPage();
            try { Settings.Save(); }
            catch (Exception ex)
            {
                Log.Error("Could not save settings", ex);
                MessageBox.Show(this, "Could not save settings: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Flash(string msg)
        {
            Text = $"{AddIn.Title} Settings ({AddIn.Version})  —  {msg}";
        }
    }
}
