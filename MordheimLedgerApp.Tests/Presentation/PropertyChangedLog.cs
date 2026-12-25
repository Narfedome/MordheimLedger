using System.ComponentModel;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Propriétés qu'un ViewModel annonce à la vue : ce que les liaisons relisent.</summary>
internal sealed class PropertyChangedLog
{
    private readonly List<string?> _names = new();

    public PropertyChangedLog(INotifyPropertyChanged source) => source.PropertyChanged += (_, e) => _names.Add(e.PropertyName);

    /// <summary>Annoncée au moins une fois, par son nom ou par un nom vide, qui fait relire toutes les propriétés.</summary>
    public bool Raised(string name) => _names.Any(n => string.IsNullOrEmpty(n) || n == name);

    public void Clear() => _names.Clear();
}
