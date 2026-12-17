using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>La bande projetée à un stade de la Fin de partie : neuve à chaque <see cref="EndOfGameSession.Draft"/>,
/// remplie par l'instantané d'ouverture puis par les contributeurs.</summary>
public sealed class WarbandDraft
{
    public ReserveCollection Reserve { get; } = new();

    public PostBattleTreasuryInput TreasuryInput { get; set; } = new();

    public int Treasury => PostBattleTreasury.Remaining(TreasuryInput);

    public int Wyrdstone { get; set; }

    public List<WarriorDraft> Warriors { get; } = new();

    /// <summary>Remplace le guerrier <paramref name="warriorId"/> par sa copie modifiée ; un guerrier absent du brouillon
    /// (décision devenue sans objet) est ignoré.</summary>
    public void UpdateWarrior(int warriorId, Func<WarriorDraft, WarriorDraft> change)
    {
        var index = Warriors.FindIndex(w => w.WarriorId == warriorId);
        if (index >= 0) Warriors[index] = change(Warriors[index]);
    }
}
