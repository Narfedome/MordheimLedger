using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Presentation.Warbands.Recruits;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps;

/// <summary>Nouveaux groupes d'Hommes de main : l'effectif par type, l'équipement (commun à tout le groupe, d'où Diviser), puis les
/// noms, une fois le nombre de groupes connu.</summary>
public sealed partial class RecruitmentStepsViewModel
{
    [RelayCommand]
    private void IncrementHenchmanGroup(WarriorRecruitRow row)
    {
        if (!CanRecruit(row, RemainingTreasury)) return;

        row.Count++;
        if (row.HenchmanGroupDrafts.Count == 0)
            row.HenchmanGroupDrafts.Add(new HenchmanGroupDraft(row, row.Archetype.Name, 1, isExistingWarband: false));
        else
            row.HenchmanGroupDrafts[^1].Count++;
        NotifyRecruitsChanged();
    }

    [RelayCommand]
    private void DecrementHenchmanGroup(WarriorRecruitRow row)
    {
        if (row.Count == 0) return;

        row.Count--;
        var last = row.HenchmanGroupDrafts[^1];
        last.Count--;
        if (last.Count == 0) row.HenchmanGroupDrafts.Remove(last);
        NotifyRecruitsChanged();
    }

    /// <summary>Passe des figurines dans un second groupe du même type, sans équipement (livre : « if your Henchman group has four
    /// warriors, and you want to buy them swords, you must buy four swords »). Les groupes sont renumérotés.</summary>
    [RelayCommand]
    private async Task SplitHenchmanGroupDraft(HenchmanGroupDraft group)
    {
        if (!group.CanSplit) return;

        var input = await Dialogs.ShowPromptAsync(Loc["WarbandsSplitGroupTitle"], string.Format(Loc["WarbandsSplitGroupPrompt"], group.Count - 1),
            initialValue: string.Empty);
        if (!int.TryParse(input, out var moved) || moved <= 0 || moved >= group.Count) return;

        group.Count -= moved;
        var groups = group.Row.HenchmanGroupDrafts;
        groups.Insert(groups.IndexOf(group) + 1, new HenchmanGroupDraft(group.Row, group.Row.Archetype.Name, moved, isExistingWarband: false));
        for (var i = 0; i < groups.Count; i++)
            groups[i].Name = $"{group.Row.Archetype.Name} {i + 1}";
        Session.NotifyDecisionsChanged();
    }

    [ObservableProperty]
    private string? recruitHenchmenNamesError;

    private bool ValidateHenchmenNames()
    {
        var unnamed = NewHenchmanGroups.FirstOrDefault(g => string.IsNullOrWhiteSpace(g.Name));
        RecruitHenchmenNamesError = unnamed is null ? null : string.Format(Loc["WarbandsWarriorNameRequired"], unnamed.Row.Name);
        return unnamed is null;
    }
}
