using CommunityToolkit.Mvvm.ComponentModel;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Result;

/// <summary>Un vainqueur possible de la partie connectée (un joueur, ou null pour le match nul).</summary>
public sealed partial class WinnerOptionRow(string? playerId, string label) : ObservableObject
{
    public string? PlayerId { get; } = playerId;
    public string Label { get; } = label;

    [ObservableProperty]
    private bool isSelected;
}
