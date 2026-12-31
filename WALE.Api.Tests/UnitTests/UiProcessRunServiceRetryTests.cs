using FakeItEasy;
using Microsoft.AspNetCore.SignalR;
using WALE.Api.Areas.BFF.SignalR;
using WALE.Api.Services;
using WALE.ProcessFile.Core.Interfaces;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;

namespace WALE.Api.Tests.UnitTests;

public class UiProcessRunServiceRetryTests
{
    private const int ProcessRunId = 1;

    /// Well past the retry limit, but finite: if the loop ever stops giving up again, the write
    /// eventually succeeds and the test fails on its assertions rather than hanging.
    private const int KeepsFailing = 20;

    private static readonly TimeSpan[] AllRetryDelays =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];

    private readonly IClientProxy _clients = A.Fake<IClientProxy>();
    private readonly SkipDelaysTimeProvider _timeProvider = new();
    private readonly List<int> _writtenBatchSizes = [];

    [Fact]
    public async Task WhenABatchKeepsFailing_ThenTheRunRefreshStopsAndReportsFailure()
    {
        var service = Service(failedWrites: KeepsFailing);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateLicenceListProcessRunAsync(ProcessRunId));

        Assert.Equal("write failed", exception.Message);
        Assert.Equal([75, 75, 75, 75], _writtenBatchSizes);
        Assert.Equal(AllRetryDelays, _timeProvider.Delays);
        Assert.Equal(["ProcessFailed"], Notifications());
    }

    [Fact]
    public async Task WhenABatchKeepsFailing_ThenTheRefreshByLicenceNumberStopsWithTheError()
    {
        var service = Service(failedWrites: KeepsFailing);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateProcessRunByLicenceNumbersAsync(ProcessRunId, ["01/001"]));

        Assert.Equal("write failed", exception.Message);
        Assert.Equal([75, 75, 75, 75], _writtenBatchSizes);
        Assert.Equal(AllRetryDelays, _timeProvider.Delays);
        Assert.Empty(Notifications());
    }

    [Fact]
    public async Task WhenABatchRecoversOnTheLastRetry_ThenTheRefreshCompletes()
    {
        var service = Service(failedWrites: 3);

        await service.UpdateLicenceListProcessRunAsync(ProcessRunId);

        Assert.Equal([75, 75, 75, 75, 25], _writtenBatchSizes);
        Assert.Equal(AllRetryDelays, _timeProvider.Delays);
        Assert.Equal(["ProcessCompleted"], Notifications());
    }

    [Fact]
    public async Task WhenNothingFails_ThenEachBatchIsWrittenOnce()
    {
        var service = Service(failedWrites: 0);

        await service.UpdateLicenceListProcessRunAsync(ProcessRunId);

        Assert.Equal([75, 25], _writtenBatchSizes);
        Assert.Empty(_timeProvider.Delays);
        Assert.Equal(["ProcessCompleted"], Notifications());
    }

    /// 100 rows, so two batches: 75 then 25.
    private UiProcessRunService Service(int failedWrites)
    {
        var modelService = A.Fake<ILicenceListItemModelService>();
        var repository = A.Fake<ILicenceListRepository>();
        var hubContext = A.Fake<IHubContext<ProcessHub>>();

        A.CallTo(() => modelService.ConvertToUpsertLicenceListItems(
                A<IEnumerable<OutputListDataItem>>._))
            .Returns(Enumerable.Range(1, 100)
                .Select(id => new UpsertLicenceListItem { LicenceId = id })
                .ToList());

        A.CallTo(() => repository.UpsertLicenceListItemManyAsync(
                A<IReadOnlyCollection<UpsertLicenceListItem>>._,
                A<CancellationToken>._))
            .ReturnsLazily((IReadOnlyCollection<UpsertLicenceListItem> batch, CancellationToken _) =>
            {
                _writtenBatchSizes.Add(batch.Count);

                return _writtenBatchSizes.Count <= failedWrites
                    ? Task.FromException(new InvalidOperationException("write failed"))
                    : Task.CompletedTask;
            });

        A.CallTo(() => hubContext.Clients.All).Returns(_clients);

        return new UiProcessRunService(
            A.Fake<IAbstractionLicenceOutputService>(),
            modelService,
            repository,
            A.Fake<IOutputService>(),
            hubContext,
            _timeProvider);
    }

    private string[] Notifications() =>
        Fake.GetCalls(_clients)
            .Select(call => call.GetArgument<string>(0)!)
            .ToArray();

    /// Records each requested delay and ends it straight away.
    private sealed class SkipDelaysTimeProvider : TimeProvider
    {
        public List<TimeSpan> Delays { get; } = [];

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            Delays.Add(dueTime);

            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }
}
