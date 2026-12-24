using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Recrutement tel que l'aperçu l'affichait à Terminer : les renforts avec leur coût, et les choix des recrues servis par
/// la réserve.</summary>
public sealed record RecruitmentDecisions(IReadOnlyList<HenchmanTopUpDecision> TopUps, IReadOnlySet<EquipmentPick> ServedReservePicks)
{
    public static RecruitmentDecisions Empty { get; } = new([], new HashSet<EquipmentPick>());
}

public sealed record HenchmanTopUpDecision(ExistingHenchmanTopUp TopUp, int Cost);
