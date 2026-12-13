using Microsoft.Extensions.Options;
using TimeTracker.App.Services;
using TimeTracker.App.ViewModels;
using TimeTracker.Core.Configuration;
using TimeTracker.Core.Models;
using TimeTracker.Data;
using Xunit;

namespace TimeTracker.Tests;

public sealed class ScreenEventsViewModelTests
{
    [Fact]
    public void RangeStatusUsesDisplayedSecondsAndUpdatesWhenEitherEndpointChanges()
    {
        var repository = new TimeEntryRepository(new SqliteConnectionFactory(":memory:"));
        var viewModel = new ScreenEventsViewModel(repository, new WindowsSessionHistory(), Options.Create(new AppRuntimeOptions()));
        var start = new DateTime(2026, 12, 13, 23, 59, 59, DateTimeKind.Utc).AddMilliseconds(900);
        var updatedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, e) => updatedProperties.Add(e.PropertyName);

        viewModel.PickStartCommand.Execute(EventAt(start));
        Assert.Empty(viewModel.RangeStatusText);
        Assert.False(viewModel.CanCreateEntry);

        viewModel.PickEndCommand.Execute(EventAt(start.AddMilliseconds(50)));
        Assert.Contains("after Start", viewModel.RangeStatusText);
        Assert.False(viewModel.CanCreateEntry);

        updatedProperties.Clear();
        viewModel.PickEndCommand.Execute(EventAt(start.AddMilliseconds(200)));
        Assert.Equal("Total duration  00:00:01", viewModel.RangeStatusText);
        Assert.True(viewModel.CanCreateEntry);
        Assert.Contains(nameof(ScreenEventsViewModel.RangeStatusText), updatedProperties);

        viewModel.PickEndCommand.Execute(EventAt(start.AddHours(25).AddMinutes(12).AddSeconds(3)));
        Assert.Equal("Total duration  25:12:03", viewModel.RangeStatusText);

        updatedProperties.Clear();
        viewModel.PickStartCommand.Execute(EventAt(start.AddMinutes(1)));
        Assert.Equal("Total duration  25:11:03", viewModel.RangeStatusText);
        Assert.Contains(nameof(ScreenEventsViewModel.RangeStatusText), updatedProperties);
    }

    private static ScreenSessionEventViewModel EventAt(DateTime utc) => new(new ScreenSessionEvent { OccurredUtc = utc });
}
