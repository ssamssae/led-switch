using System;
using System.Collections.Generic;
using LEDSwitch.Platform;

namespace LEDSwitch.Tests.Fakes;

public sealed class FakeTaskScheduler : ITaskScheduler
{
    public Dictionary<string, string> Tasks { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Calls { get; } = new();
    public Action<string>? OnDelete { get; set; }
    public Action<string>? OnRegister { get; set; }
    public Action<string>? OnRun { get; set; }
    public bool Exists(string name) => Tasks.ContainsKey(name);
    public void Register(string name, string xml) { Calls.Add("register:" + name); OnRegister?.Invoke(name); Tasks[name] = xml; }
    public void Delete(string name) { Calls.Add("delete:" + name); OnDelete?.Invoke(name); Tasks.Remove(name); }
    public void Run(string name) { Calls.Add("run:" + name); OnRun?.Invoke(name); }
}
