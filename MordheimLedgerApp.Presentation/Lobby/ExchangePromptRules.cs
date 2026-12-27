namespace MordheimLedgerApp.Presentation.Lobby;

/// <summary>Ce que l'écran permet à la fenêtre d'échange en ce moment.</summary>
/// <param name="IsShown">La fenêtre est affichée, ou en train de s'ouvrir.</param>
/// <param name="IsCovered">Une autre page modale (dialog, sélecteur, formulaire) est au-dessus de la fenêtre, ou affichée
/// à sa place.</param>
/// <param name="IsForeground">L'appli est au premier plan : Android refuse d'ouvrir ou de fermer une page modale sinon.</param>
/// <param name="IsNavigating">Un changement de page est en cours.</param>
/// <param name="IsBusy">Un chargement ou un enregistrement est en cours, ou l'écran vient de changer.</param>
public readonly record struct ExchangePromptScreen(bool IsShown, bool IsCovered, bool IsForeground, bool IsNavigating, bool IsBusy);

/// <summary>Ce que la fenêtre d'échange doit faire.</summary>
public enum ExchangePromptAction
{
    /// <summary>Rien pour l'instant : un changement de l'écran ou de la file redemandera la décision.</summary>
    None,

    Open,
    Close,

    /// <summary>Redemander bientôt : rien n'annonce la fin de ce qui est en cours.</summary>
    Retry,
}

/// <summary>Quand ouvrir et fermer la fenêtre d'échange. Fermer dépile la page modale du dessus, quelle qu'elle soit : la
/// fenêtre ne bouge que lorsqu'elle est seule en jeu.</summary>
public static class ExchangePromptRules
{
    /// <param name="wanted">La fenêtre devrait être affichée (<see cref="ExchangePromptViewModel.IsOpen"/>).</param>
    /// <param name="screen">État de l'écran.</param>
    public static ExchangePromptAction Decide(bool wanted, ExchangePromptScreen screen)
    {
        if (wanted == screen.IsShown || screen.IsCovered || !screen.IsForeground) return ExchangePromptAction.None;
        if (screen.IsNavigating || (wanted && screen.IsBusy)) return ExchangePromptAction.Retry;
        return wanted ? ExchangePromptAction.Open : ExchangePromptAction.Close;
    }
}
