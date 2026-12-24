namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Écriture à Terminer du jet de Disponibilité des Vétérans ; l'ordre du pipeline est dans
/// EndOfGamePageViewModel.ApplyEndOfGameAsync.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Étape "Disponibilité des Vétérans" (livre, étape 5 - EndOfGamePageViewModel.
    /// IsAvailableVeteransStep) : toujours présente dans le wizard, donc VeteranExperienceRoll est
    /// toujours renseigné ici (bloqué par ValidateAvailableVeteransStep sinon). Contrairement à un
    /// premier essai de ce chantier, ce pool n'est PAS persisté sur Warband - retour utilisateur
    /// 2026-08-28, texte du livre à l'appui ("Nouvelles recrues et groupes d'Hommes de main existants",
    /// p.144) : ce jet ne sert qu'à recruter DURANT CETTE séquence (étape 8, pas encore construite), les
    /// points excédentaires sont perdus, rien ne se cumule d'une Fin de Partie à l'autre. Juste une
    /// entrée d'Historique pour trace du jet, aucun état durable.</summary>
    private void ApplyAvailableVeterans(List<string> sentences)
    {
        if (!int.TryParse(VeteranExperienceRoll, out var pool)) return;

        sentences.Add(string.Format(Loc["HistoryAvailableVeteransSentence"], pool));
    }
}
