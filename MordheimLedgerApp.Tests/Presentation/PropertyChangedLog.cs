using System.ComponentModel;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Noms des propriétés qu'un ViewModel annonce à la vue, dans l'ordre : ce que les liaisons relisent.</summary>
internal sealed class PropertyChangedLog
{
    private readonly List<string?> _names = new();

    public PropertyChangedLog(INotifyPropertyChanged source) => source.PropertyChanged += (_, e) => _names.Add(e.PropertyName);

    public bool Raised(string name) => _names.Contains(name);

    public void Clear() => _names.Clear();
}
