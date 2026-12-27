namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ids provisoires, dans le brouillon, des guerriers créés par l'Exploration, les captifs, l'engagement d'un
/// personnage spécial ou d'un Franc-Tireur et le recrutement : loin de ceux des promus (-1, -2..., AdvanceStepsViewModel).
/// Du plus grand au plus petit, ils suivent l'ordre de création en base : WarbandDraftComparison apparie dans cet ordre
/// deux guerriers de même type et de même nom (Zombies offerts, puis captifs devenus Zombies).</summary>
public static class CreatedWarriorDraftIds
{
    public const int FreeHiredSword = int.MinValue + 1002;
    public const int FreeHenchmen = int.MinValue + 1001;
    public const int CaptiveZombies = int.MinValue + 1000;

    /// <summary>Personnage spécial engagé, par ordre d'engagement (partenaire d'un duo compris).</summary>
    public static int DramatisPersona(int index) => CaptiveZombies - 1 - index;

    /// <summary>Franc-Tireur engagé contre de l'or.</summary>
    public const int HiredSword = int.MinValue + 501;

    /// <summary>Recrue, par ordre de création : les Héros, puis les nouveaux groupes d'Hommes de main.</summary>
    public static int Recruit(int index) => int.MinValue + 500 - index;
}
