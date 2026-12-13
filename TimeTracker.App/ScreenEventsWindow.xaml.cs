using System.Windows;
using TimeTracker.App.ViewModels;
using TimeTracker.Core.Diagnostics;

namespace TimeTracker.App;

public partial class ScreenEventsWindow : Window
{
    public ScreenEventsWindow(ScreenEventsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Closed += (_, _) => viewModel.CancelLoad();
    }

    public ScreenEventsViewModel ViewModel => (ScreenEventsViewModel)DataContext;

    private void OnCreateEntryClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanCreateEntry || ViewModel.StartEvent is not { } start || ViewModel.EndEvent is not { } end ||
            Owner?.DataContext is not MainViewModel main) return;

        try
        {
            var dialog = new SessionEntryWindow(start, end, main.SaveSessionEntryAsync) { Owner = this };
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            ExceptionLog.Write(ex, "Open the time entry popup from session history");
            ViewModel.Error = $"Could not open the time entry window. See {ExceptionLog.FileName}.";
        }
    }
}
