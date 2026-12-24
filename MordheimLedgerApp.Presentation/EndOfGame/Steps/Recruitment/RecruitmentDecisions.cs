using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Recrutement tel que l'aperçu l'affichait à Terminer : les renforts avec leur coût, et les choix des recrues servis par
/// la réserve et l'archivage de la bande.</summary>
public sealed record RecruitmentDecisions(IReadOnlyList<HenchmanTopUpDecision> TopUps, IReadOnlySet<EquipmentPick> ServedReservePicks,
    bool ArchivesWarband)
{
    public static RecruitmentDecisions Empty { get; } = new([], new HashSet<EquipmentPick>(), ArchivesWarband: false);
}

public sealed record HenchmanTopUpDecision(ExistingHenchmanTopUp TopUp, int Cost);
