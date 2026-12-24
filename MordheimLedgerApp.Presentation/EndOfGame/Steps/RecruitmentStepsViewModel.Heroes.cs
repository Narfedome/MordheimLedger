using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Héros recrutés : l'effectif par type, puis une étape par recrue pour son nom et son équipement.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    public IReadOnlyList<WarriorNameSlot> RecruitedHeroes => RecruitedHeroRows.SelectMany(r => r.NameSlots).ToList();

    /// <summary>Fiche du type de guerrier, pas encore un guerrier de la bande.</summary>
    [RelayCommand]
    private Task ShowWarriorDetail(WarriorRecruitRow row) => Dialogs.ShowWarriorArchetypeDetailAsync(row.Archetype.Id);

    [RelayCommand]
    private void IncrementRecruit(WarriorRecruitRow row)
    {
        if (!CanRecruit(row, RemainingTreasury)) return;

        row.Count++;
        var slot = new WarriorNameSlot(row, isExistingWarband: false);
        row.NameSlots.Add(slot);
        RenumberHeroes(row);
        // Un vrai nom, pas un Placeholder : Suivant refuse un nom vide.
        slot.Name = slot.ArchetypeLabel;
        NotifyRecruitsChanged();
    }

    [RelayCommand]
    private void DecrementRecruit(WarriorRecruitRow row)
    {
        if (row.Count == 0) return;

        row.Count--;
        row.NameSlots.RemoveAt(row.NameSlots.Count - 1);
        RenumberHeroes(row);
        NotifyRecruitsChanged();
    }

    private static void RenumberHeroes(WarriorRecruitRow row)
    {
        for (var i = 0; i < row.NameSlots.Count; i++)
            row.NameSlots[i].ArchetypeLabel = row.NameSlots.Count > 1 ? $"{row.Archetype.Name} {i + 1}" : row.Archetype.Name;
    }

    private void NotifyRecruitsChanged()
    {
        RefreshEligibility();
        Session.NotifyDecisionsChanged();
    }

    [ObservableProperty]
    private string? recruitHeroDetailError;

    /// <summary>Suivant est-il permis sur l'étape de ce Héros ? Il lui faut un nom, sa mutation si elle est obligatoire (Mutant,
    /// « must start the game with one or more mutations ») et un solde positif, déjà signalé par son bandeau.</summary>
    public bool CanGoNextOnHeroDetail(WarriorNameSlot hero)
    {
        RecruitHeroDetailError =
            string.IsNullOrWhiteSpace(hero.Name) ? string.Format(Loc["WarbandsWarriorNameRequired"], hero.Row.Name)
            : RecruitmentRules.IsMissingMandatoryMutation(hero.Row.Archetype.MustStartWithMutation, hero.Mutations.Count)
                ? string.Format(Loc["WarbandsMandatoryMutationMissing"], hero.Name.Trim())
            : null;
        return RecruitHeroDetailError is null && !IsTreasuryBlocked;
    }
}
