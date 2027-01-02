using System.Windows.Threading;
using SeedBomb.Services.Ui;
using Xunit;

namespace SeedBomb.Wpf.Tests;

public class WpfUiDispatcherTests
{
    [Fact]
    public void Inline_dispatcher_runs_the_action_on_the_caller()
    {
        var ran = 0;
        new InlineUiDispatcher().Post(() => ran = Environment.CurrentManagedThreadId);
        Assert.Equal(Environment.CurrentManagedThreadId, ran);
    }

    [Fact]
    public async Task Inline_timer_never_ticks()
    {
        var ticks = 0;
        var timer = new InlineUiDispatcher().CreateTimer(TimeSpan.FromMilliseconds(1), () => ticks++);
        timer.Start();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        timer.Stop();
        Assert.Equal(0, ticks);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_when_there_is_no_dispatcher()
    {
        var ran = false;
        new WpfUiDispatcher(() => null).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_on_the_dispatcher_thread()
    {
        var ran = false;
        var current = Dispatcher.CurrentDispatcher;
        new WpfUiDispatcher(() => current).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_after_shutdown()
    {
        Dispatcher? dead = null;
        var thread = new Thread(() =>
        {
            dead = Dispatcher.CurrentDispatcher;
            dead.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        var ran = false;
        new WpfUiDispatcher(() => dead).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public async Task Wpf_dispatcher_marshals_to_a_live_pumping_thread()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var uiThreadId = 0;
        var thread = new Thread(() =>
        {
            uiThreadId = Environment.CurrentManagedThreadId;
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        var dispatcher = await ready.Task;

        var ranOn = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        new WpfUiDispatcher(() => dispatcher).Post(() => ranOn.SetResult(Environment.CurrentManagedThreadId));
        Assert.Equal(uiThreadId, await ranOn.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        dispatcher.InvokeShutdown();
    }
}