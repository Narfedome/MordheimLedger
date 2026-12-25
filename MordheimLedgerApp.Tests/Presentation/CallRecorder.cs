using System.Reflection;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Faux d'un service Core pour les tests unitaires : note chaque appel, ne fait rien et rend une tâche terminée
/// (valeur par défaut, ou celle posée par Returns). Pour les interfaces trop larges pour un faux écrit à la main (IWarbandService).</summary>
public class CallRecorder<T> : DispatchProxy where T : class
{
    public List<(string Method, object?[] Args)> Calls { get; } = new();

    private readonly Dictionary<string, object?> _results = new();

    /// <summary>Valeur rendue (dans une tâche terminée) par les appels de cette méthode, au lieu de la valeur par défaut.</summary>
    public void Returns(string method, object? result) => _results[method] = result;

    private readonly Dictionary<string, Exception> _failures = new();

    /// <summary>Les appels de cette méthode échouent.</summary>
    public void Throws(string method, Exception exception) => _failures[method] = exception;

    public static (T Service, CallRecorder<T> Recorder) Create()
    {
        var proxy = Create<T, CallRecorder<T>>();
        return (proxy, (CallRecorder<T>)(object)proxy);
    }

    /// <summary>Arguments des appels de cette méthode, dans l'ordre.</summary>
    public List<object?[]> CallsTo(string method) => Calls.Where(c => c.Method == method).Select(c => c.Args).ToList();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add((targetMethod!.Name, args ?? []));
        if (_failures.TryGetValue(targetMethod.Name, out var failure)) throw failure;
        var type = targetMethod.ReturnType;
        if (type == typeof(Task)) return Task.CompletedTask;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var result = type.GetGenericArguments()[0];
            var value = _results.TryGetValue(targetMethod.Name, out var given) ? given
                : result.IsValueType ? Activator.CreateInstance(result) : null;
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [value]);
        }
        return type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
    }
}
