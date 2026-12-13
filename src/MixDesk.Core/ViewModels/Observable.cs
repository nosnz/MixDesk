using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace MixDesk.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Raised for user-facing parameter changes (not meters) so settings can be autosaved.</summary>
    public static event Action? AnyParamChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, Action? apply = null, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        apply?.Invoke();
        Raise(name);
        AnyParamChanged?.Invoke();
        return true;
    }

    /// <summary>Meter-style update: notifies without triggering autosave.</summary>
    protected void SetQuiet<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }
}

public sealed class RelayCommand : ICommand
{
    readonly Action<object?> run;
    public RelayCommand(Action<object?> run) => this.run = run;
    public RelayCommand(Action run) => this.run = _ => run();
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? p) => true;
    public void Execute(object? p) => run(p);
}
