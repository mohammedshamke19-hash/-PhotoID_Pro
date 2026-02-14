using System;
using System.Threading.Tasks;
using System.Windows.Input;
using Serilog;

namespace UI_WPF.ViewModels.Base;

/// <summary>
/// فئة RelayCommand البسيطة - تنفذ أوامر بسيطة بدون معاملات نوعية
/// </summary>
public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Predicate<object?>? _canExecute;

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute), "يجب توفير تابع للتنفيذ");
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter)
    {
        try
        {
            _execute(parameter);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في تنفيذ الأمر");
            throw;
        }
    }
}

/// <summary>
/// فئة RelayCommand النوعية - تنفذ أوامر مع معاملات نوعية محددة
/// </summary>
public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Predicate<T?>? _canExecute;

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public RelayCommand(Action<T?> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter)
    {
        try
        {
            var typedParameter = parameter is T t ? t : default;
            return _canExecute?.Invoke(typedParameter) ?? true;
        }
        catch { return false; }
    }

    public void Execute(object? parameter)
    {
        try
        {
            var typedParameter = parameter is T t ? t : default;
            _execute(typedParameter);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في تنفيذ الأمر من نوع {Type}", typeof(T).Name);
            throw;
        }
    }
}

/// <summary>
/// فئة RelayCommandAsync - تنفذ عمليات غير متزامنة
/// </summary>
public class RelayCommandAsync : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Predicate<object?>? _canExecute;
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public RelayCommandAsync(Func<object?, Task> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute?.Invoke(parameter) ?? true);

    public async void Execute(object? parameter)
    {
        try
        {
            if (!CanExecute(parameter)) return;
            _isExecuting = true;
            CommandManager.InvalidateRequerySuggested();
            await _execute(parameter);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في العملية غير المتزامنة");
        }
        finally
        {
            _isExecuting = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

/// <summary>
/// فئة RelayCommandAsync النوعية - تنفذ عمليات غير متزامنة مع معاملات نوعية
/// </summary>
public class RelayCommandAsync<T> : ICommand
{
    private readonly Func<T?, Task> _execute;
    private readonly Predicate<T?>? _canExecute;
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public RelayCommandAsync(Func<T?, Task> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter)
    {
        if (_isExecuting) return false;
        try
        {
            var typedParameter = parameter is T t ? t : default;
            return _canExecute?.Invoke(typedParameter) ?? true;
        }
        catch { return false; }
    }

    public async void Execute(object? parameter)
    {
        try
        {
            if (!CanExecute(parameter)) return;
            _isExecuting = true;
            CommandManager.InvalidateRequerySuggested();
            var typedParameter = parameter is T t ? t : default;
            await _execute(typedParameter);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في العملية غير المتزامنة من نوع {Type}", typeof(T).Name);
        }
        finally
        {
            _isExecuting = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
