using System;
using System.Collections.Generic;
using Issekai.Simulation.Common;
using Xunit;

namespace Issekai.Simulation.Tests;

public class StateMachineTests
{
    private enum TestState
    {
        A,
        B,
        C,
    }

    /// <summary>État de test qui note ses appels dans un journal partagé.</summary>
    private sealed class RecordingState : IState
    {
        private readonly string _name;
        private readonly List<string> _log;

        public RecordingState(string name, List<string> log)
        {
            _name = name;
            _log = log;
        }

        public Action? OnEnter { get; set; }

        public void Enter()
        {
            _log.Add($"enter {_name}");
            OnEnter?.Invoke();
        }

        public void Update(double delta) => _log.Add($"update {_name}");

        public void Exit() => _log.Add($"exit {_name}");
    }

    [Fact]
    public void Change_state_calls_exit_then_enter()
    {
        var log = new List<string>();
        var machine = new StateMachine<TestState>();
        machine.Register(TestState.A, new RecordingState("A", log));
        machine.Register(TestState.B, new RecordingState("B", log));

        machine.ChangeState(TestState.A);
        machine.ChangeState(TestState.B);
        machine.Update(0.016);

        Assert.Equal(new[] { "enter A", "exit A", "enter B", "update B" }, log);
        Assert.Equal(TestState.B, machine.CurrentId);
    }

    [Fact]
    public void Requesting_current_state_again_does_nothing()
    {
        var log = new List<string>();
        var machine = new StateMachine<TestState>();
        machine.Register(TestState.A, new RecordingState("A", log));

        machine.ChangeState(TestState.A);
        machine.ChangeState(TestState.A);

        Assert.Equal(new[] { "enter A" }, log);
    }

    [Fact]
    public void Change_requested_during_enter_is_applied_after_it()
    {
        var log = new List<string>();
        var machine = new StateMachine<TestState>();
        var a = new RecordingState("A", log);
        machine.Register(TestState.A, a);
        machine.Register(TestState.B, new RecordingState("B", log));
        a.OnEnter = () => machine.ChangeState(TestState.B);

        machine.ChangeState(TestState.A);

        Assert.Equal(new[] { "enter A", "exit A", "enter B" }, log);
        Assert.Equal(TestState.B, machine.CurrentId);
    }

    [Fact]
    public void State_changed_event_reports_previous_and_new()
    {
        var machine = new StateMachine<TestState>();
        machine.Register(TestState.A, new RecordingState("A", new List<string>()));
        machine.Register(TestState.C, new RecordingState("C", new List<string>()));
        var changes = new List<(TestState?, TestState)>();
        machine.StateChanged += (from, to) => changes.Add((from, to));

        machine.ChangeState(TestState.A);
        machine.ChangeState(TestState.C);

        Assert.Equal(new (TestState?, TestState)[] { (null, TestState.A), (TestState.A, TestState.C) }, changes);
    }

    [Fact]
    public void Unregistered_state_throws()
    {
        var machine = new StateMachine<TestState>();
        Assert.Throws<InvalidOperationException>(() => machine.ChangeState(TestState.A));
    }
}
