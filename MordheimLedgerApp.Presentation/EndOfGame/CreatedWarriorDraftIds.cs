namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ids provisoires, dans le brouillon, des guerriers créés par l'Exploration et les captifs : loin de ceux des
/// promus (-1, -2..., AdvanceStepsViewModel). Du plus grand au plus petit, ils suivent l'ordre de création en base :
/// WarbandDraftComparison apparie dans cet ordre deux guerriers de même type et de même nom (Zombies offerts, puis
/// captifs devenus Zombies).</summary>
public static class CreatedWarriorDraftIds
{
    public const int FreeHiredSword = int.MinValue + 2;
    public const int FreeHenchmen = int.MinValue + 1;
    public const int CaptiveZombies = int.MinValue;
}
