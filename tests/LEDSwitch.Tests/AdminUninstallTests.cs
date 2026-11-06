using System;
using System.Collections.Generic;
using LEDSwitch.Platform;
using LEDSwitch.Service;
using LEDSwitch.Tests.Fakes;
using Xunit;

namespace LEDSwitch.Tests;

public sealed class AdminUninstallTests
{
    private sealed class Log : ILog { public void Info(string message) { } }
    private sealed class Signals : IServiceSignals
    {
        public readonly List<InstanceSignal> Sent = new();
        public List<string>? Order;
        public bool Deny;
        public string? AcquireFailure => null;
        public ServiceClaim TryAcquireService() => ServiceClaim.Acquired;
        public void Signal(InstanceSignal signal)
        {
            if (Deny) throw new UnauthorizedAccessException();
            Sent.Add(signal);
            Order?.Add("signal:" + signal);
        }
        public InstanceSignal? Wait(System.Threading.CancellationToken cancellationToken) => null;
    }

    [Fact]
    public void AdminUninstall_order_and_keeps_pawnio()
    {
        var order = new List<string>();
        var tasks = new FakeTaskScheduler();
        tasks.Tasks["LED Switch Service"] = "<task/>";
        tasks.OnDelete = name => order.Add("task:" + name);
        var files = new FakeFileSystem { OnDeleteDirectory = path => order.Add("delete:" + path) };
        var signals = new Signals { Order = order };
        new AdminUninstall(tasks, files, signals, new Log(), path => order.Add("kill:" + path), delay => order.Add("wait:" + delay))
            .Run();
        Assert.Equal(new[]
        {
            "signal:Quit",
            "wait:" + TimeSpan.FromSeconds(10),
            "kill:" + AppPaths.ProgramFilesDir,
            "task:LED Switch Service",
            "delete:" + AppPaths.ProgramFilesDir
        }, order);
        Assert.Equal(InstanceSignal.Quit, Assert.Single(signals.Sent));
        Assert.Equal(new[] { AppPaths.ProgramFilesDir }, files.Deletes);
        Assert.DoesNotContain(order, step => step.Contains("PawnIO"));
        Assert.DoesNotContain(tasks.Calls, call => call.Contains("PawnIO"));
    }

    [Fact]
    public void Admin_uninstall_continues_when_quit_signal_is_denied()
    {
        var order = new List<string>();
        var tasks = new FakeTaskScheduler();
        tasks.Tasks["LED Switch Service"] = "<task/>";
        tasks.OnDelete = name => order.Add("task:" + name);
        var files = new FakeFileSystem { OnDeleteDirectory = path => order.Add("delete:" + path) };
        var signals = new Signals { Deny = true };
        var log = new ListLog();
        new AdminUninstall(tasks, files, signals, log, path => order.Add("kill:" + path), delay => order.Add("wait:" + delay)).Run();
        Assert.Equal(new[]
        {
            "wait:" + TimeSpan.FromSeconds(10),
            "kill:" + AppPaths.ProgramFilesDir,
            "task:LED Switch Service",
            "delete:" + AppPaths.ProgramFilesDir
        }, order);
        Assert.Contains(log.Lines, line => line.Contains("signal-denied · UnauthorizedAccessException"));
    }

    private sealed class ListLog : ILog { public readonly List<string> Lines = new(); public void Info(string message) => Lines.Add(message); }
}
