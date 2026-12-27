using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Ce que le groupe Recrutement lit du Codex : la bande, avec son effectif maximum, et les types de guerrier qu'elle
/// recrute, Héros et Hommes de main.</summary>
public sealed record RecruitmentCatalog(WarbandArchetype WarbandArchetype, IReadOnlyList<WarriorArchetype> WarriorArchetypes)
{
    public static RecruitmentCatalog Empty { get; } = new(new WarbandArchetype(), []);
}
