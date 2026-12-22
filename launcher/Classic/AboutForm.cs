using System.Diagnostics;

namespace GRIDAutosportVR;

// Help / About (F1 or ? in the header), as GRID2VR: version and build, links, updates and the README.
internal sealed class AboutForm : LauncherForm
{
    private readonly UpdatesPanel updates;
    public AppRelease? AvailableUpdate => updates.AvailableUpdate;

    public AboutForm(string? gameFolder, bool sessionIdle, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null, bool checkNow = true)
    {
        Text = Branding.Title + " — Help / About";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(820, 680); MinimumSize = new Size(560, 540);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false; MinimizeBox = false;

        var tabs = new ModernTabs { Name = "HelpTabs", Dock = DockStyle.Fill };
        var about = new TabPage("About") { AutoScroll = true };
        var instructions = new TabPage("Instructions") { Padding = new Padding(16) };
        tabs.TabPages.AddRange([about, instructions]);
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(20), ColumnCount = 1 };
        content.ColumnStyles.Add(new(SizeType.Percent, 100)); about.Controls.Add(content);
        AddText(content, Branding.Title).Font = new Font(Font.FontFamily, 20, FontStyle.Bold);
        AddText(content, $"Version {BuildInfo.Version} — {BuildInfo.Channel}").Name = "BuildVersion";
        AddText(content, $"Build: {BuildInfo.Revision} — {BuildInfo.Built}").Name = "BuildDetails";
        AddText(content, "Developed by Bohloney").Font = new Font(Font, FontStyle.Bold);
        AddText(content, "Native stereo VR with head tracking for GRID Autosport, with a desktop launcher for direct Practice and Race sessions, driving controls, seat positions and redrawn cockpit textures.");
        var links = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        var read = new Button { Text = "Instructions", Name = "ShowInstructions", AutoSize = true };
        read.Click += (_, _) => tabs.SelectedTab = instructions;
        links.Controls.Add(read);
        void Link(string text, string target)
        {
            var button = new Button { Text = text, AutoSize = true, Tag = target };
            button.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { MessageBox.Show(this, ex.Message, Branding.Title); }
            };
            links.Controls.Add(button);
        }
        Link("GitHub / report an issue", Branding.Repository + "/issues");
        Link("Releases", Branding.Repository + "/releases");
        content.Controls.Add(links);
        updates = new UpdatesPanel(gameFolder, releaseCheck); content.Controls.Add(updates);
        updates.SetIdle(sessionIdle);
        Shown += async (_, _) => await updates.Start(forceCheck: checkNow);

        var readme = Path.Combine(AppContext.BaseDirectory, "README.md");
        var body = new RichTextBox
        {
            Name = "InstructionText", AccessibleName = "Instructions", Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
            DetectUrls = true, ScrollBars = RichTextBoxScrollBars.Vertical,
            Text = File.Exists(readme) ? File.ReadAllText(readme) : "README.md is not beside the launcher. See " + Branding.Repository + ".",
        };
        body.LinkClicked += (_, e) => { try { Process.Start(new ProcessStartInfo(e.LinkText!) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } };
        instructions.Controls.Add(body);

        var close = new Button { Text = "Close", Name = "CloseAbout", AutoSize = true, DialogResult = DialogResult.Cancel };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        footer.Controls.Add(close); CancelButton = close;
        Controls.Add(tabs); Controls.Add(footer);
        content.SizeChanged += (_, _) =>
        {
            foreach (var label in content.Controls.OfType<Label>()) label.MaximumSize = new Size(Math.Max(1, content.ClientSize.Width - content.Padding.Horizontal - 16), 0);
        };
    }

    private static Label AddText(TableLayoutPanel content, string text)
    {
        var label = new Label { Text = text, AutoSize = true, MaximumSize = new Size(720, 0), Margin = new Padding(0, 0, 0, 12) };
        content.Controls.Add(label); return label;
    }
}
