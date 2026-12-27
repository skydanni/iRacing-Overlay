using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;

namespace IRacingOverlay.App;

public partial class ConfigWindow : Window
{
    public event Action? EditRequested;
    public event Action? TrackAgainRequested;
    /// <summary>Einstellungen des Python-Overlays aus dieser Datei übernehmen</summary>
    public event Action<string>? ImportRequested;
    public event Action? UndoImportRequested;

    private readonly ConfigModel _model;

    public ConfigWindow(ConfigModel model)
    {
        InitializeComponent();
        DataContext = _model = model;
        Deactivated += (_, _) => model.Keypad.Cancel();     // sonst würde die nächste Taste in einem anderen Programm verschluckt
        // Wer die Uhrzeit tippt und gleich zurück ins Spiel klickt, hat das Feld noch nicht verlassen.
        Deactivated += (_, _) => CommitText();
        Closing += (_, _) => CommitText();
        MaxHeight = SystemParameters.WorkArea.Height + 14;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SourceInitialized += (_, _) => Native.RoundCorners(new WindowInteropHelper(this).Handle);
        // Maximierte Fenster ohne Rahmen ragen sonst über den Bildschirmrand hinaus.
        StateChanged += (_, _) => Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnTrackAgain(object sender, RoutedEventArgs e)
    {
        TrackAgainRequested?.Invoke();
        ((Button)sender).Content = "Wird neu aufgezeichnet";
        ((Button)sender).IsEnabled = false;
    }

    private static T Row<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    private void OnNewProfile(object sender, RoutedEventArgs e) => _model.AddProfile(_model.Profiles[^1].Profile, "Neues Profil");

    private void OnCopyProfile(object sender, RoutedEventArgs e)
    {
        var p = Row<ProfileRow>(sender);
        _model.AddProfile(p.Profile, p.Name + " Kopie");
    }

    private void OnDeleteProfile(object sender, RoutedEventArgs e) => _model.Delete(Row<ProfileRow>(sender));

    private void OnNameKey(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Escape) box.Text = Row<ProfileRow>(sender).Name;
        else if (e.Key != Key.Enter) return;
        e.Handled = true;
        box.GetBindingExpression(TextBox.TextProperty).UpdateSource();
        Keyboard.ClearFocus();
    }

    private void CommitText()
    {
        if (FocusManager.GetFocusedElement(this) is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private void OnTimeInput(object sender, TextCompositionEventArgs e) => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void OnTimeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        CommitText();
        ((TextBox)sender).SelectAll();
    }

    /// <summary>Nach zwei Ziffern übernehmen und von der Stunde zu den Minuten springen</summary>
    private void OnTimeChanged(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (!box.IsKeyboardFocused || box.Text.Length != 2 || !e.Changes.Any(c => c.AddedLength is > 0 and < 2)) return;
        BindingExpression text = box.GetBindingExpression(TextBox.TextProperty);
        if (text.ResolvedSourcePropertyName == nameof(OverlayRow.AlarmHour)) box.MoveFocus(new(FocusNavigationDirection.Next));
        else text.UpdateSource();
    }

    private void OnTimeFocus(object sender, KeyboardFocusChangedEventArgs e) => ((TextBox)sender).SelectAll();

    /// <summary>Ein Klick markiert immer beide Ziffern, damit die nächste Eingabe sie ersetzt.</summary>
    private void OnTimeMouse(object sender, MouseButtonEventArgs e)
    {
        ((TextBox)sender).Focus();
        ((TextBox)sender).SelectAll();
        e.Handled = true;
    }

    private void OnPickKey(object sender, RoutedEventArgs e) => _model.Keypad.Wait(Row<KeyRow>(sender));

    private void OnClearKey(object sender, RoutedEventArgs e) => _model.Keypad.Clear(Row<KeyRow>(sender));

    private void OnNumpad(object sender, RoutedEventArgs e) => _model.Keypad.UseNumpad();

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Einstellungen des alten Overlays wählen", Filter = "Einstellungen (iRacing_Overlay*.json)|iRacing_Overlay*.json|Alle Dateien|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        if (dialog.ShowDialog(this) == true) ImportRequested?.Invoke(dialog.FileName);
    }

    private void OnUndoImport(object sender, RoutedEventArgs e) => UndoImportRequested?.Invoke();

    private void OnLogos(object sender, RoutedEventArgs e) => OpenFolder(Logos.Folder);

    private void OnLogFolder(object sender, RoutedEventArgs e) => OpenFolder(Path.GetDirectoryName(Path.GetFullPath(Log.File))!);

    private static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Write("Ordner: " + e.Message); }
    }

    private void OnEdit(object sender, RoutedEventArgs e) => EditRequested?.Invoke();
}
