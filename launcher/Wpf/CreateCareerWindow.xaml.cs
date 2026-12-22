namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

// A new career: its name and what it starts from. Create makes it and selects it.
internal sealed partial class CreateCareerWindow : DialogWindow
{
    public CreateCareerWindow(ProfileStore store)
    {
        InitializeComponent();
        Rule.Text = CareerList.NameRule; Notes.Text = CareerList.CreateNotes;
        foreach (var (start, label) in CareerList.Starts)
            Starts.Children.Add(new RadioButton { Content = label, Tag = start, IsChecked = start == CareerStart.Fresh, IsEnabled = start != CareerStart.Completed || store.CanComplete });
        ProfileName.TextChanged += (_, _) => ShowName(); ShowName();
        Create.Click += (_, _) =>
        {
            Create.IsEnabled = false; Mouse.OverrideCursor = Cursors.Wait;
            string? problem;
            try { problem = CareerList.Create(store, ProfileName.Text, (CareerStart)Starts.Children.OfType<RadioButton>().First(start => start.IsChecked == true).Tag); }
            finally { Mouse.OverrideCursor = null; ShowName(); }
            if (problem is null) { Accept(); return; }
            Problem.Text = problem; Problem.Visibility = Visibility.Visible;
        };
        Loaded += (_, _) => ProfileName.Focus();
    }

    private void ShowName() => Create.IsEnabled = ProfileStore.IsValidNewName(ProfileName.Text);
}
