using MordheimLedgerApp.Components.Dialogs;
using Plugin.Maui.Onboarding;
using Plugin.Maui.Onboarding.Internals;
using Plugin.Maui.Onboarding.Views;

namespace MordheimLedgerApp.Services
{
    /// <summary>
    /// Visites guidées courtes (projecteur + bulle, cf. ThirdParty/PluginMauiOnboarding), reprises de
    /// Resonance (DmTools) : une par écran, affichée la première fois qu'on y arrive plutôt qu'en un seul
    /// parcours au démarrage, pour ne pas submerger l'utilisateur. Chacune commence par une bulle centrée
    /// qui présente l'écran dans son ensemble, puis met ses contrôles en lumière un par un. Elles ne font
    /// qu'expliquer, sans demander de créer quoi que ce soit. Chaque écran déclenche la sienne
    /// (WarbandListPage, WarbandDetailPage, LibraryPage, WarbandEditDialog - une visite par étape de
    /// l'assistant de création) ; une visite passée ou terminée ne revient plus, sauf via « Revoir »
    /// dans les Paramètres.
    /// </summary>
    public class AppTourService
    {
        // Clés des contrôles mis en lumière, posées dans le XAML via OnboardingTargetBehavior. Quand une
        // clé est portée par plusieurs éléments (gabarit de ligne ou de carte, vue réutilisée), le
        // registre du plugin retient le plus haut à l'écran sur la page courante.
        public const string WarbandRowKey = "Tour.WarbandRow";
        public const string WarbandPlayKey = "Tour.WarbandPlay";
        public const string WarbandCreateKey = "Tour.WarbandCreate";
        public const string WarbandEditKey = "Tour.WarbandEdit";
        public const string WarbandDeleteKey = "Tour.WarbandDelete";

        public const string DetailSummaryKey = "Tour.DetailSummary";
        public const string DetailGameKey = "Tour.DetailGame";
        public const string DetailInventoryKey = "Tour.DetailInventory";
        public const string DetailTabsKey = "Tour.DetailTabs";
        public const string DetailGroupKey = "Tour.DetailGroup";
        public const string DetailCardKey = "Tour.DetailCard";
        public const string DetailCardPhotoKey = "Tour.DetailCardPhoto";
        public const string DetailCardEditKey = "Tour.DetailCardEdit";
        public const string DetailCardEnemiesKey = "Tour.DetailCardEnemies";
        public const string DetailCardStatsKey = "Tour.DetailCardStats";
        public const string DetailCardChipsKey = "Tour.DetailCardChips";
        public const string DetailCardXpKey = "Tour.DetailCardXp";

        public const string CodexSectionKey = "Tour.CodexSection";
        public const string CodexFilterKey = "Tour.CodexFilter";
        public const string CodexTileKey = "Tour.CodexTile";
        public const string CodexTileInfoKey = "Tour.CodexTileInfo";
        public const string CodexActionsKey = "Tour.CodexActions";

        public const string WizardStepKey = "Tour.WizardStep";
        public const string WizardNameKey = "Tour.WizardName";
        public const string WizardFreeModeKey = "Tour.WizardFreeMode";
        public const string WizardArchetypeKey = "Tour.WizardArchetype";
        public const string WizardNavKey = "Tour.WizardNav";
        public const string WizardBudgetKey = "Tour.WizardBudget";
        public const string WizardRecruitsKey = "Tour.WizardRecruits";
        public const string WizardEquipmentKey = "Tour.WizardEquipment";

        public const string LobbyCodeKey = "Tour.LobbyCode";
        public const string LobbyPlayersKey = "Tour.LobbyPlayers";
        public const string LobbyFooterKey = "Tour.LobbyFooter";

        private const string WarbandsTourKey = "mordheim-warbands";
        private const string DetailTourKey = "mordheim-warband-detail";
        // Étape photo de la fiche (1.3) livrée à part : qui avait déjà terminé la visite de la fiche ne la
        // reverrait jamais, d'où une mini-visite de rattrapage avec cette seule étape (cf. StartDetailTourAsync).
        private const string DetailPhotoTourKey = "mordheim-warband-detail-photo";
        // Compteur d'ennemis : il n'existe que pendant une partie, donc rarement à la première visite de la fiche.
        private const string DetailEnemiesTourKey = "mordheim-warband-detail-enemies";
        private const string CodexTourKey = "mordheim-codex";
        private const string WizardGeneralTourKey = "mordheim-wizard-general";
        private const string WizardWarriorsTourKey = "mordheim-wizard-warriors";
        private const string WizardEquipmentTourKey = "mordheim-wizard-equipment";
        private const string LobbyTourKey = "mordheim-lobby";

        private static readonly string[] AllTourKeys =
            [WarbandsTourKey, DetailTourKey, DetailPhotoTourKey, DetailEnemiesTourKey, CodexTourKey, WizardGeneralTourKey, WizardWarriorsTourKey, WizardEquipmentTourKey, LobbyTourKey];

        // Seules plateformes où le plugin sait lire la position d'un contrôle à l'écran (cf.
        // OnboardingBoundsExtensions) : ailleurs, chaque étape attendrait 10 s pour rien.
#if ANDROID || IOS || WINDOWS
        public static bool IsSupported => !E2EMode.IsEnabled; // pas de visite pendant les tests de bout en bout
#else
        public static bool IsSupported => false;
#endif

        private readonly OnboardingCoordinator _coordinator = new();

        private static LocalizationService Loc => LocalizationService.Instance;

        /// <summary>Une visite est affichée, ou sur le point de l'être : la place de ses cibles est relevée une seule fois.</summary>
        public bool IsTourActive => _coordinator.IsTourActive;

        public event EventHandler? TourEnded
        {
            add => _coordinator.TourEnded += value;
            remove => _coordinator.TourEnded -= value;
        }

        public bool IsWarbandsTourPending => IsPending(WarbandsTourKey);
        public bool IsDetailTourPending => IsPending(DetailTourKey);
        public bool IsDetailPhotoTourPending => IsPending(DetailPhotoTourKey);
        public bool IsDetailEnemiesTourPending => IsPending(DetailEnemiesTourKey);
        public bool IsCodexTourPending => IsPending(CodexTourKey);
        public bool IsWizardGeneralTourPending => IsPending(WizardGeneralTourKey);
        public bool IsWizardWarriorsTourPending => IsPending(WizardWarriorsTourKey);
        public bool IsWizardEquipmentTourPending => IsPending(WizardEquipmentTourKey);
        public bool IsLobbyTourPending => IsPending(LobbyTourKey);

        /// <summary>Fait revenir toutes les visites, chacune à la prochaine arrivée sur son écran.</summary>
        public void ResetAll()
        {
            foreach (var key in AllTourKeys)
                OnboardingCompletionStore.SetCompleted(key, false);
        }

        // Lancée seulement avec au moins une bande (cf. WarbandListPage) : sur une liste vide, l'état vide
        // dit déjà quoi faire, et la visite attend la première bande.
        public Task StartWarbandsTourAsync(Page? owner = null) => StartAsync(owner, OnboardingTourBuilder.Create(WarbandsTourKey)
            .AddStep(Intro("TourWarbandsIntroTitle", "TourWarbandsIntroBody"))
            .AddStep(Step(WarbandRowKey, "TourWarbandRowTitle", "TourWarbandRowBody"))
            .AddStep(Step(WarbandPlayKey, "TourWarbandPlayTitle", "TourWarbandPlayBody"))
            .AddStep(Step(WarbandCreateKey, "TourWarbandCreateTitle", "TourWarbandCreateBody"))
            .AddStep(Step(WarbandEditKey, "TourWarbandEditTitle", "TourWarbandEditBody"))
            .AddStep(Step(WarbandDeleteKey, "TourWarbandDeleteTitle", "TourWarbandDeleteBody"))
            .Build());

        /// <param name="hasHeroes">Faux sur une bande sans héros vivant : les étapes sur la carte d'un
        /// guerrier sont alors sautées (le plugin attendrait sinon 10 s une cible absente).</param>
        /// <param name="hasInventory">Le bouton Réserve n'apparaît qu'une fois un objet mis de côté.</param>
        /// <param name="hasEnemiesCounter">Vrai pendant une partie : le compteur d'ennemis remplace le crayon des Héros, et
        /// son étape celle du crayon.</param>
        public Task StartDetailTourAsync(bool hasHeroes, bool hasInventory, bool hasEnemiesCounter, Page? owner = null)
        {
            var builder = OnboardingTourBuilder.Create(DetailTourKey)
                .AddStep(Intro("TourDetailIntroTitle", "TourDetailIntroBody"))
                .AddStep(Step(DetailSummaryKey, "TourDetailSummaryTitle", "TourDetailSummaryBody"))
                .AddStep(Step(DetailGameKey, "TourDetailGameTitle", "TourDetailGameBody"));
            if (hasInventory)
                builder.AddStep(Step(DetailInventoryKey, "TourDetailInventoryTitle", "TourDetailInventoryBody"));
            builder.AddStep(Step(DetailTabsKey, "TourDetailTabsTitle", "TourDetailTabsBody"))
                .AddStep(Step(DetailGroupKey, "TourDetailGroupTitle", "TourDetailGroupBody"));
            if (hasHeroes)
            {
                builder.AddStep(Step(DetailCardKey, "TourDetailCardTitle", "TourDetailCardBody"))
                    .AddStep(PhotoStep());
                builder.AddStep(hasEnemiesCounter ? EnemiesStep() : Step(DetailCardEditKey, "TourDetailCardEditTitle", "TourDetailCardEditBody"));
                builder.AddStep(Step(DetailCardStatsKey, "TourDetailCardStatsTitle", "TourDetailCardStatsBody"))
                    .AddStep(Step(DetailCardChipsKey, "TourDetailCardChipsTitle", "TourDetailCardChipsBody"))
                    .AddStep(Step(DetailCardXpKey, "TourDetailCardXpTitle", "TourDetailCardXpBody"));
                // L'étape photo est vue ici : pas de visite de rattrapage ensuite.
                OnboardingCompletionStore.SetCompleted(DetailPhotoTourKey, true);
                if (hasEnemiesCounter) OnboardingCompletionStore.SetCompleted(DetailEnemiesTourKey, true);
            }

            return StartAsync(owner, builder.Build());
        }

        /// <summary>Rattrapage pour qui a terminé la visite de la fiche avant l'arrivée de l'étape photo
        /// (à lancer seulement sur une bande avec au moins un héros, la miniature visée étant sur sa carte).</summary>
        public Task StartDetailPhotoTourAsync(Page? owner = null) => StartAsync(owner, OnboardingTourBuilder.Create(DetailPhotoTourKey)
            .AddStep(PhotoStep())
            .Build());

        /// <summary>À quoi sert le compteur d'ennemis hors de combat : une seule étape, à la première partie lancée (ou au
        /// retour sur une partie en cours), le compteur devant être à l'écran.</summary>
        public Task StartDetailEnemiesTourAsync(Page? owner = null) => StartAsync(owner, OnboardingTourBuilder.Create(DetailEnemiesTourKey)
            .AddStep(EnemiesStep())
            .Build());

        private static OnboardingStep EnemiesStep() => Step(DetailCardEnemiesKey, "TourDetailCardEnemiesTitle", "TourDetailCardEnemiesBody");

        private static OnboardingStep PhotoStep() => Step(DetailCardPhotoKey, "TourDetailCardPhotoTitle", "TourDetailCardPhotoBody");

        /// <param name="hasTiles">Faux tant que les types de bande ne sont pas chargés : les étapes sur
        /// une tuile sont alors sautées.</param>
        public Task StartCodexTourAsync(bool hasTiles, Page? owner = null)
        {
            var builder = OnboardingTourBuilder.Create(CodexTourKey)
                .AddStep(Intro("TourCodexIntroTitle", "TourCodexIntroBody"))
                .AddStep(Step(CodexSectionKey, "TourCodexSectionTitle", "TourCodexSectionBody"))
                .AddStep(Step(CodexFilterKey, "TourCodexFilterTitle", "TourCodexFilterBody"));
            if (hasTiles)
            {
                builder.AddStep(Step(CodexTileKey, "TourCodexTileTitle", "TourCodexTileBody"))
                    .AddStep(Step(CodexTileInfoKey, "TourCodexTileInfoTitle", "TourCodexTileInfoBody") with
                    {
                        // Cercle serré sur l'icône : la zone tactile du bouton (44 points) débordait sur l'image
                        // de la tuile.
                        Shape = OnboardingSpotlightShape.Circle,
                        SpotlightPadding = -6
                    });
            }

            return StartAsync(owner, builder
                .AddStep(Step(CodexActionsKey, "TourCodexActionsTitle", "TourCodexActionsBody"))
                .Build());
        }

        public Task StartWizardGeneralTourAsync() => StartAsync(null, OnboardingTourBuilder.Create(WizardGeneralTourKey)
            .AddStep(Intro("TourWizardIntroTitle", "TourWizardIntroBody"))
            .AddStep(Step(WizardStepKey, "TourWizardStepTitle", "TourWizardStepBody"))
            .AddStep(Step(WizardNameKey, "TourWizardNameTitle", "TourWizardNameBody"))
            .AddStep(Step(WizardArchetypeKey, "TourWizardArchetypeTitle", "TourWizardArchetypeBody"))
            .AddStep(Step(WizardFreeModeKey, "TourWizardFreeModeTitle", "TourWizardFreeModeBody"))
            .AddStep(Step(WizardNavKey, "TourWizardNavTitle", "TourWizardNavBody"))
            .Build());

        public Task StartWizardWarriorsTourAsync() => StartAsync(null, OnboardingTourBuilder.Create(WizardWarriorsTourKey)
            .AddStep(Step(WizardBudgetKey, "TourWizardBudgetTitle", "TourWizardBudgetBody"))
            .AddStep(Step(WizardRecruitsKey, "TourWizardRecruitsTitle", "TourWizardRecruitsBody"))
            .Build());

        public Task StartWizardEquipmentTourAsync() => StartAsync(null, OnboardingTourBuilder.Create(WizardEquipmentTourKey)
            .AddStep(Step(WizardEquipmentKey, "TourWizardEquipmentTitle", "TourWizardEquipmentBody"))
            .Build());

        /// <summary>Salle d'attente d'une partie connectée, au premier passage (hôte ou invité).</summary>
        /// <param name="isHost">Le QR et le code ne s'affichent que chez l'hôte, dont le pied ne fait pas la même chose.</param>
        /// <param name="isOpen">Faux une fois la salle d'attente fermée (l'hôte a lancé la partie) : la visite ne
        /// s'affiche pas par-dessus la fiche, elle reste à voir la fois suivante.</param>
        public Task StartLobbyTourAsync(bool isHost, Func<bool> isOpen)
        {
            var builder = OnboardingTourBuilder.Create(LobbyTourKey)
                .AddStep(Intro("TourLobbyIntroTitle", "TourLobbyIntroBody"));
            if (isHost)
                builder.AddStep(Step(LobbyCodeKey, "TourLobbyCodeTitle", "TourLobbyCodeBody"));
            return StartAsync(null, builder
                .AddStep(Step(LobbyPlayersKey, "TourLobbyPlayersTitle", "TourLobbyPlayersBody"))
                .AddStep(Step(LobbyFooterKey, isHost ? "TourLobbyStartTitle" : "TourLobbyWaitTitle",
                    isHost ? "TourLobbyStartBody" : "TourLobbyWaitBody"))
                .Build(), isOpen);
        }

        /// <summary>Salle d'attente fermée pendant sa visite (partie lancée ou fermée par l'hôte) : ferme la visite, qui
        /// reste à voir la fois suivante.</summary>
        public Task InterruptLobbyTourAsync() => _coordinator.InterruptTourAsync(LobbyTourKey);

        private static bool IsPending(string tourKey) => IsSupported && !OnboardingCompletionStore.IsCompleted(tourKey);

        private static OnboardingStep Step(string targetKey, string titleKey, string bodyKey) => new()
        {
            TargetKey = targetKey,
            Title = Loc[titleKey],
            Description = Loc[bodyKey]
        };

        // Bulle centrée, sans projecteur : présente l'écran avant d'en détailler les contrôles.
        private static OnboardingStep Intro(string titleKey, string bodyKey) => Step(string.Empty, titleKey, bodyKey);

        // Sans effet si une autre visite est déjà en cours : celle-ci reste en attente et reviendra à la
        // prochaine arrivée sur son écran.
        // owner : la page dont la visite présente les contrôles (liste, fiche, Codex). Si elle n'est plus celle
        // affichée au moment de lancer (formulaire ouvert pendant le chargement de la fiche...), la visite ne
        // démarre pas par-dessus un autre écran : elle reste en attente et reviendra au retour sur sa page.
        // canShow : même contrôle pour un formulaire, qui sait lui-même s'il est encore ouvert.
        private async Task StartAsync(Page? owner, OnboardingTour tour, Func<bool>? canShow = null)
        {
            if (!IsSupported) return;

            // L'overlay est lui-même une page modale : attendre qu'aucun dialog ne soit en train d'être
            // empilé/dépilé (cf. DialogNavigationGate) avant de le pousser par-dessus.
            await DialogNavigationGate.RunAsync(() => Task.CompletedTask, "AppTourService.Start");
            if (owner is not null) canShow = () => Shell.Current?.CurrentPage == owner;
            if (canShow?.Invoke() == false) return;

            OnboardingTooltipCard.NextLabel = Loc["TourNext"];
            OnboardingTooltipCard.DoneLabel = Loc["TourDone"];
            OnboardingTooltipCard.SkipLabel = Loc["TourSkip"];
            ApplyThemeColors();

            await _coordinator.StartTourIfNotCompletedAsync(tour, canShow: canShow);
        }

        // Relu à chaque lancement : la palette a pu changer entre deux visites. La bulle et la lueur
        // prennent la surface et l'accent de la palette ; le voile, lui, reste noir quel que soit le thème.
        private void ApplyThemeColors()
        {
            var resources = Application.Current!.Resources;
            var accent = (Color)resources["AppAccent"];

            _coordinator.TooltipBackgroundColor = (Color)resources["AppSurface"];
            _coordinator.TooltipBorderColor = accent;
            _coordinator.GlowColor = accent.WithAlpha(0.8f);
            _coordinator.ScrimColor = Colors.Black.WithAlpha(0.7f);
        }
    }
}
