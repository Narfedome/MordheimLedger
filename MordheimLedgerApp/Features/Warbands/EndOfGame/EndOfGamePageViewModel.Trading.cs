using System.ComponentModel;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Groupe Commerce (objets rares, personnages spéciaux, Grimoire, Achat/Vente, Réallouer, Marchandage) : sa logique vit dans
/// <see cref="TradingStepsViewModel"/> (Presentation). La page le construit sur sa session et réagit
/// à ce qui touche ses propres étapes : l'étape Achat n'existe qu'avec une recherche réussie, et un personnage recruté change la
/// corruption proposée.</summary>
public partial class EndOfGamePageViewModel
{
    private TradingStepsViewModel _trading = null!;

    /// <summary>Notifiée : réaffectée à chaque nouvelle session (StartSession), et les vues d'étape y lient leur
    /// BindingContext.</summary>
    public TradingStepsViewModel Trading
    {
        get => _trading;
        private set => SetProperty(ref _trading, value);
    }

    private TradingStepsViewModel CreateTrading(EndOfGameSession session)
    {
        var trading = new TradingStepsViewModel(session, Loc, _dialogs, _services.Trading, _services.SpellLearning, _services.Roster);
        trading.PropertyChanged += OnTradingPropertyChanged;
        return trading;
    }

    private void OnTradingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TradingStepsViewModel.RareItemsWithResults):
                OnPropertyChanged(nameof(StepLabel));
                OnPropertyChanged(nameof(IsLastStep));
                break;
            // Une bande qui vient d'engager la paire ne se voit plus proposer de la corrompre.
            case nameof(TradingStepsViewModel.RareItemPurchaseTotalCost):
                Mercenaries.RefreshRoster();
                break;
        }
    }
}
