using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using TimeTracker.App.ViewModels;
using TimeTracker.Core.Diagnostics;
using TimeTracker.Core.Models;

namespace TimeTracker.App;

public partial class SessionEntryWindow : Window
{
    private readonly Func<string, IReadOnlyList<(DateTime StartUtc, DateTime EndUtc)>, Task> _save;
    private readonly IReadOnlyList<(DateTime StartUtc, DateTime EndUtc)> _ranges;
    private bool _saving;

    public SessionEntryWindow(ScreenSessionEventViewModel start, ScreenSessionEventViewModel end,
        Func<string, IReadOnlyList<(DateTime StartUtc, DateTime EndUtc)>, Task> save)
    {
        InitializeComponent();
        _save = save;
        _ranges = SessionEntryRange.SplitAtLocalMidnight(start.OccurredUtc, end.OccurredUtc);
        StartText.Text = $"Start   {start.DisplayLabel}";
        EndText.Text = $"End     {end.DisplayLabel}";
        var duration = DurationFormatter.Clock(SessionEntryRange.DurationSeconds(start.OccurredUtc, end.OccurredUtc));
        DurationText.Text = _ranges.Count == 1 ? $"Duration   {duration}" :
            $"Duration   {duration} · Saves {_ranges.Count} entries split at local midnight";
        Loaded += (_, _) => DescriptionTextBox.Focus();
    }

    private void OnDescriptionChanged(object sender, TextChangedEventArgs e)
    {
        if (SaveButton is not null) SaveButton.IsEnabled = !_saving && !string.IsNullOrWhiteSpace(DescriptionTextBox.Text);
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (_saving || string.IsNullOrWhiteSpace(DescriptionTextBox.Text)) return;
        _saving = true;
        SaveButton.IsEnabled = CancelButton.IsEnabled = false;
        DescriptionTextBox.IsReadOnly = true;
        ErrorText.Text = string.Empty;
        try
        {
            await _save(DescriptionTextBox.Text.Trim(), _ranges);
        }
        catch (Exception ex)
        {
            ExceptionLog.Write(ex, "Save a time entry from session history");
            ErrorText.Text = $"Could not save the time entry. See {ExceptionLog.FileName}.";
        }
        finally
        {
            _saving = false;
            SaveButton.IsEnabled = CancelButton.IsEnabled = true;
            DescriptionTextBox.IsReadOnly = false;
        }

        if (ErrorText.Text.Length == 0 && IsVisible) DialogResult = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_saving && !Dispatcher.HasShutdownStarted) e.Cancel = true;
        base.OnClosing(e);
    }
}
