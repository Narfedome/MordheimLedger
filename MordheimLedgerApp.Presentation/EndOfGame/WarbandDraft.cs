using MordheimLedgerApp.Core.Models;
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

    /// <summary>Exemplaires consommés pendant la partie, par ligne d'équipement portée (WarriorEquipment.Id) : pris au début, utilisés en
    /// bataille ou perdus hors de combat. Déjà retirés de <see cref="Warriors"/> ; la fiche en mémoire, elle, les compte jusqu'à
    /// l'écriture.</summary>
    public Dictionary<int, int> ConsumedCopies { get; } = new();

    /// <summary>Exemplaires de cette ligne portée qui n'ont pas été consommés.</summary>
    public int CopiesLeft(WarriorEquipment line) => Math.Max(0, line.Quantity - ConsumedCopies.GetValueOrDefault(line.Id));

    /// <summary>Remplace le guerrier <paramref name="warriorId"/> par sa copie modifiée ; un guerrier absent du brouillon
    /// (décision devenue sans objet) est ignoré.</summary>
    public void UpdateWarrior(int warriorId, Func<WarriorDraft, WarriorDraft> change)
    {
        var index = Warriors.FindIndex(w => w.WarriorId == warriorId);
        if (index >= 0) Warriors[index] = change(Warriors[index]);
    }
}
