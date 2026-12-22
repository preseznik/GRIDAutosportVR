using System.Text.Json;

namespace GRIDAutosportVR;

// Settings → Career profiles, ported from GRID2VR's ProfilePanel.cs.

// Career selection is immediate and independent of graphics/control preferences (CareerList).
internal sealed class ProfilePanel : VerticalStack
{
    readonly CareerList careers;
    readonly Label used = Label("Used for all launches: Current game career");
    readonly Label message = Label("");
    readonly ListBox list = new() { Name = "CareerProfiles", AccessibleName = "Career profiles", Height = 150,
        IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
    readonly Button use = Button("Use this profile", "UseProfile"), refresh = Button("Refresh", "RefreshProfiles"),
        create = Button("Create new profile…", "CreateProfile"), delete = Button("Delete profile…", "DeleteProfile");
    readonly Label name = Label(""), status = Label(""), progress = Label(""), saved = Label(""), files = Label("");
    bool idle;
    internal Func<string?> GameFolder = () => null;

    internal ProfilePanel(ProfileStore profiles)
    {
        careers = new(profiles); Name = "ProfilePanel";
        Controls.Add(used); Controls.Add(list);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 8, 0, 12) };
        buttons.Controls.AddRange([use, refresh, create, delete]); Controls.Add(buttons);
        Controls.Add(new SettingRow("Name", name)); Controls.Add(new SettingRow("Career", status));
        Controls.Add(new SettingRow("Progress", progress));
        Controls.Add(new SettingRow("Last saved", saved)); Controls.Add(new SettingRow("Save files", files));
        Controls.Add(Label(SettingHelp.CareerNotes));
        Controls.Add(Label(SettingHelp.FreshCareerNotes));
        Controls.Add(message);
        list.SelectedIndexChanged += (_, _) => Details();
        list.DrawItem += DrawProfile;
        list.FontChanged += (_, _) => list.ItemHeight = list.Font.Height + LauncherAppearance.Px(list, 10);
        list.ItemHeight = list.Font.Height + 10;
        refresh.Click += (_, _) => Reload();
        use.Click += (_, _) => { careers.Use(Current()!); ShowCareers(); };
        create.Click += (_, _) =>
        {
            using var dialog = new CreateProfileForm(profiles);
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        };
        delete.Click += (_, _) =>
        {
            if (Current() is not { CanDelete: true } career) return;
            if (MessageBox.Show(FindForm(), career.DeleteQuestion, "Delete profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            careers.Delete(career); ShowCareers();
        };
        SetIdle(false);
    }

    CareerList.Career? Current() => list.SelectedItem as CareerList.Career;
    internal void SetIdle(bool value) { idle = value; Actions(); }
    void Actions()
    {
        create.Enabled = idle;
        use.Enabled = idle && Current() is { CanUse: true };
        delete.Enabled = idle && Current() is { CanDelete: true };
    }
    internal void Reload() { careers.Reload(); ShowCareers(); }
    void ShowCareers()
    {
        var highlighted = Current()?.Id;
        list.BeginUpdate();
        try
        {
            list.Items.Clear(); list.Items.AddRange([.. careers.Careers]);
            list.SelectedItem = careers.Highlight(highlighted);
        }
        finally { list.EndUpdate(); }
        used.Text = careers.Used; message.Text = careers.Message;
        Details();
        ReadProgress();
    }
    async void ReadProgress() { if (await careers.ReadProgressAsync(GameFolder()) && !IsDisposed && IsHandleCreated) Details(); }
    void Details()
    {
        var career = Current();
        name.Text = career?.Entry.Info?.Name ?? ""; status.Text = career?.Status ?? "";
        saved.Text = career?.Saved ?? ""; files.Text = career?.Files ?? "";
        progress.Text = career is null ? "" : careers.Progress(career);
        Actions();
    }
    void DrawProfile(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var row = (CareerList.Career)list.Items[e.Index]; var focused = (e.State & DrawItemState.Selected) != 0;
        var back = list.BackColor; var ink = list.ForeColor;
        if (focused) { back = SystemColors.Highlight; ink = SystemColors.HighlightText; }
        if (row.Active && !SystemInformation.HighContrast)
        { back = LauncherAppearance.Dark ? Color.FromArgb(83, 36, 39) : Color.FromArgb(255, 221, 219); ink = LauncherAppearance.Accent; }
        using var brush = new SolidBrush(back); e.Graphics.FillRectangle(brush, e.Bounds);
        TextRenderer.DrawText(e.Graphics, row.ToString(), e.Font, Rectangle.Inflate(e.Bounds, -8, 0), ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }
    static Label Label(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 4, 0, 10) };
    static Button Button(string text, string name) => new() { Text = text, Name = name, AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
}

internal sealed class CreateProfileForm : LauncherForm
{
    internal CreateProfileForm(ProfileStore store)
    {
        Text = "Create new profile"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; MinimizeBox = MaximizeBox = false;
        ClientSize = new Size(460, 720); MinimumSize = new Size(420, 560);
        var body = new VerticalStack { Padding = new Padding(20) };
        var input = new TextBox { Name = "ProfileName", AccessibleName = "Profile name", MaxLength = 24 };
        var fresh = new RadioButton { Text = "Fresh career", AutoSize = true, Checked = true };
        var copy = new RadioButton { Text = "Copy current game career", AutoSize = true };
        var completed = new RadioButton { Text = "100% complete career", AutoSize = true, Name = "CompletedCareer", Enabled = store.CanComplete };
        var hint = new Label { AutoSize = true, Text = "1–24 letters (A–Z) or numbers (0–9). No spaces or symbols.", Margin = new Padding(0, 8, 0, 10) };
        var explanation = new Label { AutoSize = true, Text = "Creates a separate career and selects it for the next launch. A fresh career starts with no save: in the game choose Start new game. Copy current game career starts from a copy of your Steam career. 100% complete career copies it too, then wins every championship and cup and puts every discipline at the top level, so the GRID Grand Slam, Masters Trophy and Legends Series are open; your current season stays as it is. Your existing saves are not changed.", Margin = new Padding(0, 12, 0, 12) };
        var error = new Label { AutoSize = true, UseMnemonic = false };
        var submit = new Button { Text = "Create", AutoSize = true, Enabled = false };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true }; buttons.Controls.AddRange([submit, cancel]);
        body.Controls.AddRange([new Label { Text = "Profile name", AutoSize = true }, input, hint]);
        body.Controls.AddRange([fresh, copy, completed]);
        body.Controls.AddRange([explanation, buttons, error]);
        Controls.Add(body); AutoScroll = true; AcceptButton = submit; CancelButton = cancel;
        input.TextChanged += (_, _) => submit.Enabled = ProfileStore.IsValidNewName(input.Text);
        submit.Click += (_, _) =>
        {
            try
            {
                var start = completed.Checked ? CareerStart.Completed : copy.Checked ? CareerStart.CopyCurrent : CareerStart.Fresh;
                UseWaitCursor = true; submit.Enabled = false;
                try { store.Create(input.Text, start); }
                finally { UseWaitCursor = false; submit.Enabled = ProfileStore.IsValidNewName(input.Text); }
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception problem) when (problem is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or JsonException)
            { error.Text = problem.Message; }
        };
    }
}
