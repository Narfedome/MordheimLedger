using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

/// <summary>Ce que le groupe Recrutement lit de la page (provisoire, jusqu'à l'extraction du reste de l'assistant).</summary>
public interface IRecruitmentRoster
{
    /// <summary>Tous les guerriers de la bande avant la bataille, malades compris.</summary>
    IReadOnlyList<Warrior> ActiveWarriors { get; }

    /// <summary>Figurines gagnées à l'Exploration : elles prennent une place dans la bande.</summary>
    int JoinedHeadCount { get; }

    /// <summary>Celles de ce type de guerrier.</summary>
    int JoinedCountFor(int warriorArchetypeId);
}
