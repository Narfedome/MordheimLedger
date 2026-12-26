using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Un Héros qui peut prendre la tête de la bande, à l'étape « Nouveau chef ».</summary>
public partial class LeaderCandidateRow : ObservableObject
{
    private readonly ILocalizer _loc;

    public LeaderCandidateRow(Warrior warrior, string roleName, bool isPromotedThisGame, bool isDesignatedSuccessor, ILocalizer loc)
    {
        Warrior = warrior;
        RoleName = roleName;
        IsPromotedThisGame = isPromotedThisGame;
        IsDesignatedSuccessor = isDesignatedSuccessor;
        _loc = loc;
    }

    public Warrior Warrior { get; }
    public string Name => Warrior.Name;
    public string RoleName { get; }
    public bool IsPromotedThisGame { get; }
    public bool IsDesignatedSuccessor { get; }

    /// <summary>Commandement à la fin de cette partie, progressions comprises.</summary>
    public required int Leadership { get; init; }

    /// <summary>XP à la fin de cette partie (celle de la bataille comprise) - c'est elle qui départage.</summary>
    [ObservableProperty]
    private int experience;

    [ObservableProperty]
    private bool isSelected;

    /// <summary>Proposé par l'appli (Commandement, puis XP, puis D6 ; ou successeur imposé).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubtitleText))]
    private bool isProposed;

    /// <summary>Jet de D6 de départage, vide tant qu'il n'a pas été lancé.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTieRoll))]
    private string tieRoll = string.Empty;

    public bool HasTieRoll => !string.IsNullOrEmpty(TieRoll);

    public string LeadershipText => string.Format(_loc["LeaderCandidateLeadershipFormat"], Leadership);

    public string ExperienceText => string.Format(_loc["LeaderCandidateExperienceFormat"], Experience);

    partial void OnExperienceChanged(int value) => OnPropertyChanged(nameof(ExperienceText));

    public string SubtitleText
    {
        get
        {
            var parts = new List<string> { RoleName };
            if (IsPromotedThisGame) parts.Add(_loc["LeaderCandidatePromoted"]);
            if (IsDesignatedSuccessor) parts.Add(_loc["LeaderCandidateDesignated"]);
            else if (IsProposed) parts.Add(_loc["LeaderCandidateProposed"]);
            return string.Join(" · ", parts);
        }
    }
}
