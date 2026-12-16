using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Frontend;
using PasswordManagerLocal.Common.Frontend.Views;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Ui;
using UiDispatcher = global::Avalonia.Threading.Dispatcher;
using PasswordManagerLocal.Windows.EndpointRpc.Client.Lifecycle;
using PasswordManagerLocal.Windows.Tests.Fakes.EndpointRpc.Transport;

namespace PasswordManagerLocal.Windows.Tests.Frontend.Refresh;

internal sealed class UiRefreshFixture : IAsyncDisposable
{
    public UiTestProgress Progress { get; }
    public UiRefreshEndpointState State { get; }
    public UiRefreshStreamAgent Agent { get; } = new();
    public RecordingEndpointRpcTransport Transport { get; }
    public WindowsNamedPipeFrontendBackendClient Client { get; }
    public FrontendUiSession Session { get; }
    private readonly Window _window;

    public UiRefreshFixture(UiTestProgress progress)
    {
        Progress = progress;
        State = new UiRefreshEndpointState(progress);
        Transport = new RecordingEndpointRpcTransport(State.RespondAsync);
        Client = new WindowsNamedPipeFrontendBackendClient(
            Agent, new FakeEndpointRpcClientConnector(Transport));
        var view = new MainView();
        _window = new Window { Width = 1200, Height = 900, Content = view };
        Session = new FrontendUiSession(view, new FrontendApplicationContext(
            Client, new UiRefreshBackgroundSettingsClient(), Path.GetTempPath(),
            applicationPreferencesStore: new UiRefreshPreferencesStore()), ownsBackendClient: false);
        _window.Show();
    }




    public async Task InitializeAsync(CancellationToken token)
    {
        Progress.Record("Initializing frontend session.");
        await Session.InitializeAsync().WaitAsync(token);
        Assert.IsNotNull(Session.RefreshCoordinator);
        Assert.IsTrue(Session.ViewModel!.IsAuthenticated, "The controlled remembered session must restore.");
        Progress.Record("Waiting for authenticated stream registration.");
        Assert.AreEqual(State.UserId, await Agent.AuthenticatedStreamStarted.Task.WaitAsync(token));
        await DeliverAsync(FrontendChangeScope.Everything, token);
        Progress.Record("UI fixture initialized.");
    }


    public bool HasVisibleText(string text)
    {
        return _window.GetVisualDescendants().OfType<TextBlock>()
            .Any(control => control.IsEffectivelyVisible && control.Text == text);
    }


    public Task FlushBindingsAsync(CancellationToken token)
    {
        Progress.Record("Waiting for UI binding marker.");
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Let higher-priority normal, layout and binding work run before inspecting controls.
        UiDispatcher.UIThread.Post(
            () => flushed.TrySetResult(),
            DispatcherPriority.Background);
        return flushed.Task.WaitAsync(token);
    }


    public Task WaitForDevicesLoadedAsync(CancellationToken token)
    {
        Progress.Record("Waiting for initial device-list projection.");
        var viewModel = Session.ViewModel!.ProfileViewModel;
        if (viewModel.AreDevicesLoaded)
            return Task.CompletedTask;

        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(viewModel.AreDevicesLoaded) && viewModel.AreDevicesLoaded)
                loaded.TrySetResult();
        }

        viewModel.PropertyChanged += OnPropertyChanged;
        if (viewModel.AreDevicesLoaded)
            loaded.TrySetResult();
        return AwaitAndDetachAsync();

        async Task AwaitAndDetachAsync()
        {
            try
            {
                await loaded.Task.WaitAsync(token);
                Progress.Record("Initial device-list projection completed.");
            }
            finally
            {
                viewModel.PropertyChanged -= OnPropertyChanged;
            }
        }
    }


    public async Task DeliverAsync(FrontendChangeScope scope, CancellationToken token,
        FrontendChangeStreamEventKind kind = FrontendChangeStreamEventKind.Change)
    {
        // Subscribe before publishing and buffer observations until Deliver returns the
        // actual immutable event. A later watermark in the same runtime also covers it.
        var hints = Channel.CreateBounded<FrontendChangeStreamDelivery>(64);
        void OnHint(FrontendChangeStreamDelivery hint)
        {
            if (!hints.Writer.TryWrite(hint))
                hints.Writer.TryComplete(new AssertFailedException("The test hint observer overflowed."));
        }
        Session.ChangeHintReceived += OnHint;
        try
        {
            var sent = Agent.Deliver(kind, scope);
            Progress.Record($"Waiting for {kind} hint: runtime={sent.RuntimeInstanceId}, " +
                $"sequence>={sent.Sequence}, scope={scope}, readers={Agent.ReaderCount}.");
            while (true)
            {
                var hint = await hints.Reader.ReadAsync(token);
                Progress.Record($"Observed hint: runtime={hint.RuntimeInstanceId}, sequence={hint.Sequence}.");
                if (hint.RuntimeInstanceId == sent.RuntimeInstanceId && hint.Sequence >= sent.Sequence)
                    break;
            }
            Progress.Record($"Waiting for refresh coordinator after sequence {sent.Sequence}.");
            await Session.RefreshCoordinator!.WaitForIdleAsync(token);
            await FlushBindingsAsync(token);
            Progress.Record($"Delivery and UI binding barrier completed for sequence {sent.Sequence}.");
        }
        finally
        {
            Session.ChangeHintReceived -= OnHint;
            hints.Writer.TryComplete();
        }
    }


    public Task DisposeSessionAsync() =>
        AwaitCleanupAsync("Frontend session disposal", () => Session.DisposeAsync().AsTask());


    public async ValueTask DisposeAsync()
    {
        Exception? failure = null;
        try { await DisposeSessionAsync(); }
        catch (Exception exception) { failure = exception; }
        try
        {
            Progress.Record("Closing headless window.");
            _window.Close();
            Progress.Record("Headless window closed.");
        }
        catch (Exception exception)
        {
            failure = failure is null ? exception : new AggregateException(failure, exception);
        }
        try
        {
            await AwaitCleanupAsync("Windows client disposal", () => Task.Run(async () => await Client.DisposeAsync()));
        }
        catch (Exception exception)
        {
            failure = failure is null ? exception : new AggregateException(failure, exception);
        }
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }


    private async Task AwaitCleanupAsync(string step, Func<Task> startCleanup)
    {
        Progress.Record($"{step} started.");
        var cleanup = startCleanup();
        try { await cleanup.WaitAsync(TimeSpan.FromSeconds(5)); }
        catch
        {
            BoundedUiTestRunner.ObserveFailure(cleanup);
            throw;
        }
        Progress.Record($"{step} completed.");
    }
}
