using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Options;
using TimeTracker.App.Services;
using TimeTracker.Core.Configuration;
using TimeTracker.Core.Contracts;
using TimeTracker.Core.Diagnostics;
using TimeTracker.Core.Models;

namespace TimeTracker.App.ViewModels;

public sealed partial class ScreenEventsViewModel(IScreenSessionEventRepository repository, WindowsSessionHistory history,
    IOptions<AppRuntimeOptions> options) : ObservableObject
{
    private const int PageSize = 50;
    private int _pageIndex;
    private int _totalCount;
    private int? _throughId;

    [ObservableProperty] private ICollectionView? _events;
    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _error = string.Empty;
    [ObservableProperty] private string _windowsWarning = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OlderPageCommand), nameof(NewerPageCommand), nameof(RefreshCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartText), nameof(CanCreateEntry), nameof(RangeStatusText))]
    private ScreenSessionEventViewModel? _startEvent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EndText), nameof(CanCreateEntry), nameof(RangeStatusText))]
    private ScreenSessionEventViewModel? _endEvent;

    public string StartText => StartEvent?.DisplayLabel ?? "Choose an event";
    public string EndText => EndEvent?.DisplayLabel ?? "Choose an event";
    public bool CanCreateEntry => SelectedDurationSeconds > 0;
    public string RangeStatusText
    {
        get
        {
            if (SelectedDurationSeconds is not { } seconds) return string.Empty;
            return seconds > 0 ? $"Total duration  {DurationFormatter.Clock(seconds)}" :
                "Choose an end time at least one displayed second after Start.";
        }
    }

    private long? SelectedDurationSeconds => StartEvent is { } start && EndEvent is { } end
        ? SessionEntryRange.DurationSeconds(start.OccurredUtc, end.OccurredUtc) : null;

    private static bool CanPickEvent(ScreenSessionEventViewModel? sessionEvent) => sessionEvent is not null;
    private bool CanRefresh() => !IsBusy;
    private bool CanGoOlder() => !IsBusy && (_pageIndex + 1L) * PageSize < _totalCount;
    private bool CanGoNewer() => !IsBusy && _pageIndex > 0;

    [RelayCommand(CanExecute = nameof(CanPickEvent))]
    private void PickStart(ScreenSessionEventViewModel? sessionEvent) => StartEvent = sessionEvent;

    [RelayCommand(CanExecute = nameof(CanPickEvent))]
    private void PickEnd(ScreenSessionEventViewModel? sessionEvent) => EndEvent = sessionEvent;

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync(CancellationToken cancellationToken) => LoadPageAsync(0, true, cancellationToken);

    [RelayCommand(CanExecute = nameof(CanGoOlder))]
    private Task OlderPageAsync(CancellationToken cancellationToken) => LoadPageAsync(_pageIndex + 1, false, cancellationToken);

    [RelayCommand(CanExecute = nameof(CanGoNewer))]
    private Task NewerPageAsync(CancellationToken cancellationToken) => LoadPageAsync(_pageIndex - 1, false, cancellationToken);

    public void CancelLoad()
    {
        RefreshCommand.Cancel();
        OlderPageCommand.Cancel();
        NewerPageCommand.Cancel();
    }

    private async Task LoadPageAsync(int pageIndex, bool refreshWindows, CancellationToken cancellationToken)
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = string.Empty;
        try
        {
            if (refreshWindows && options.Value.SessionEvents.Enabled)
                await ImportWindowsEventsAsync(cancellationToken);

            var throughId = refreshWindows ? null : _throughId;
            var page = await Task.Run(() => repository.GetSessionEventsPageAsync(pageIndex, PageSize, throughId, cancellationToken),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var view = new ListCollectionView(page.Events.Select(e => new ScreenSessionEventViewModel(e)).ToList());
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ScreenSessionEventViewModel.GroupDate)));
            Events = view;
            _pageIndex = page.PageIndex;
            _totalCount = page.TotalCount;
            _throughId = page.ThroughId;
            SummaryText = page.TotalCount == 0 ? "No saved events for this computer" :
                $"Page {page.PageIndex + 1} of {(page.TotalCount - 1) / PageSize + 1} · {page.TotalCount:N0} events";
        }
        catch (Exception ex)
        {
            ExceptionLog.Write(ex, "Load screen lock/unlock history page");
            if (!cancellationToken.IsCancellationRequested)
                Error = $"Could not load saved history. Try Refresh or see {ExceptionLog.FileName}.";
        }
        finally { IsBusy = false; }
    }

    private async Task ImportWindowsEventsAsync(CancellationToken cancellationToken)
    {
        try
        {
            WindowsWarning = await Task.Run(async () =>
            {
                var (events, warning) = history.ReadRecentEvents(cancellationToken);
                await repository.ImportSessionEventsAsync(events, cancellationToken);
                return warning;
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExceptionLog.Write(ex, "Import recent Windows session events");
            WindowsWarning = $"Could not refresh from Windows. Saved history is still available. See {ExceptionLog.FileName}.";
        }
    }
}

public sealed record ScreenSessionEventViewModel(ScreenSessionEvent Event)
{
    public int Id => Event.Id;
    public string EventType => Event.EventType;
    public DateTime OccurredUtc => Event.OccurredUtc;
    public DateTime OccurredLocal => OccurredUtc.ToLocalTime();
    public DateTime GroupDate => OccurredLocal.Date;
    public string DisplayLabel => $"{OccurredLocal:MMM d, yyyy HH:mm:ss} · {EventType}";
}
