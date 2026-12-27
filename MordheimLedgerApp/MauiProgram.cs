using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Core;
using ZXing.Net.Maui.Controls;
using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Features.Library;
using MordheimLedgerApp.Features.Library.EquipmentItems;
using MordheimLedgerApp.Features.Library.EquipmentLists;
using MordheimLedgerApp.Features.Library.Injuries;
using MordheimLedgerApp.Features.Library.Skills;
using MordheimLedgerApp.Features.Library.Spells;
using MordheimLedgerApp.Features.Library.SpecialRules;
using MordheimLedgerApp.Features.Library.Mutations;
using MordheimLedgerApp.Features.Library.HiredSwords;
using MordheimLedgerApp.Features.Library.DramatisPersonae;
using MordheimLedgerApp.Features.Library.MagicSchools;
using MordheimLedgerApp.Features.Library.RacialProfiles;
using MordheimLedgerApp.Features.Library.Races;
using MordheimLedgerApp.Features.Library.WarbandArchetypes;
using MordheimLedgerApp.Features.Library.WarriorArchetypes;
using MordheimLedgerApp.Features.Onboarding;
using MordheimLedgerApp.Features.Settings;
using MordheimLedgerApp.Features.Warbands;
using MordheimLedgerApp.Services;
using Microsoft.Extensions.Logging;
using MordheimLedgerApp.Features.Warbands.CreateEdit;
using MordheimLedgerApp.Features.Warbands.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp
{
    public static class MauiProgram
    {
        static readonly string dbPath = Path.Combine(FileSystem.AppDataDirectory, "mordheimledger.db3");

        public static MauiApp CreateMauiApp()
        {
            // Diagnostic du crash natif intermittent au sélecteur de règles spéciales (voir CrashLogger) -
            // capte tout ce qui échapperait normalement au débogueur (exception sur un thread pool/Task
            // non observée, thread hors dispatcher UI). Actif en Debug ET Release, contrairement à
            // builder.Logging.AddDebug() plus bas.
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                CrashLogger.Log($"AppDomain.UnhandledException (IsTerminating={e.IsTerminating}): {e.ExceptionObject}");
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                CrashLogger.LogException("TaskScheduler.UnobservedTaskException", e.Exception);
                e.SetObserved();
            };
            CrashLogger.Log("CreateMauiApp start");

            EnsureDatabaseFileExists();

            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                // QR codes (v2, lot 3) : affichage partout, lecture par la caméra sous Android seulement.
                .UseBarcodeReader()
                .UseMauiCommunityToolkit(options =>
                {
                    // Every popup in the app (themed dialogs) draws its own card (Border): disable
                    // the toolkit's default shape/shadow to avoid a double outline (known white-border
                    // bug on Windows).
                    options.SetPopupOptionsDefaults(new DefaultPopupOptionsSettings
                    {
                        Shape = null,
                        Shadow = null
                    });
                })
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                    fonts.AddFont("Font Awesome 7 Free-Regular-400.otf", "FontRegular");
                    fonts.AddFont("Font Awesome 7 Brands-Regular-400.otf", "FontBrands");
                    fonts.AddFont("Font Awesome 7 Free-Solid-900.otf", "FontSolid");
                    fonts.AddFont("rpgawesome-webfont.ttf", "RpgAwesome");
                })
#if WINDOWS
                // ScrollableTabStripView (Components/ScrollableTabStrip) : ni la molette ni
                // PanGestureRecognizer (drag) ne pilotent le ScrollViewer natif sur WinUI - limitation
                // connue de MAUI sur Windows, le pan cross-plateforme est câblé pour le tactile/stylet,
                // pas le clic-glisser souris pur, et le remappage molette verticale→scroll horizontal
                // natif de WinUI ne traverse pas non plus le wrapper MAUI. Fix ciblé sur le seul
                // ScrollViewer natif portant cet AutomationId (voir ScrollableTabStripView.xaml) plutôt
                // qu'un mapping global sur tous les ScrollView de l'appli.
                .ConfigureMauiHandlers(handlers =>
                {
                    Microsoft.Maui.Handlers.ScrollViewHandler.Mapper.AppendToMapping("DragScrollTabStrip", (handler, view) =>
                    {
                        if (view.AutomationId != "DragScrollTabStrip") return;
                        var scrollViewer = handler.PlatformView;
                        scrollViewer.HorizontalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden;

                        scrollViewer.PointerWheelChanged += (_, e) =>
                        {
                            var delta = e.GetCurrentPoint(scrollViewer).Properties.MouseWheelDelta;
                            scrollViewer.ChangeView(scrollViewer.HorizontalOffset - delta, null, null, true);
                            e.Handled = true;
                        };

                        Windows.Foundation.Point? dragStart = null;
                        var dragStartOffset = 0d;
                        scrollViewer.PointerPressed += (_, e) =>
                        {
                            var point = e.GetCurrentPoint(scrollViewer);
                            if (!point.Properties.IsLeftButtonPressed) return;
                            dragStart = point.Position;
                            dragStartOffset = scrollViewer.HorizontalOffset;
                            scrollViewer.CapturePointer(e.Pointer);
                        };
                        scrollViewer.PointerMoved += (_, e) =>
                        {
                            if (dragStart is not { } start) return;
                            var deltaX = e.GetCurrentPoint(scrollViewer).Position.X - start.X;
                            scrollViewer.ChangeView(dragStartOffset - deltaX, null, null, true);
                        };
                        scrollViewer.PointerReleased += (_, e) =>
                        {
                            dragStart = null;
                            scrollViewer.ReleasePointerCapture(e.Pointer);
                        };
                    });
                })
#endif
#if ANDROID
                // Soulignement et curseur des champs : Android les teinte avec l'accent du thème natif
                // (colorAccent, bleu ciel dans colors.xml), hors palette. Teintés ici avec l'accent de la
                // palette quand le champ a le focus, la couleur du texte sinon. colors.xml n'est pas modifié :
                // son accent ressort aussi dans les listes natives (voir SelectionMode="None" partout).
                .ConfigureMauiHandlers(handlers =>
                {
                    // Après le mapping Background de MAUI : il recrée le fond (calque de couleur + soulignement
                    // natif) à chaque changement de BackgroundColor, ce qui effacerait la teinte.
                    Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping(nameof(IView.Background), (handler, _) => TintTextField(handler.PlatformView));
                    Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping(nameof(IView.Background), (handler, _) => TintTextField(handler.PlatformView));
                })
#endif
                ;

            // officialSeed : synchro du contenu officiel au lancement dès que les JSON embarqués (empreinte,
            // voir SeedContent) diffèrent de ceux reçus par la base - voir AppDatabase.SyncOfficialContentAsync.
            builder.Services.AddSingleton(new AppDatabase(dbPath, OfficialContentService.OpenEmbeddedSeedAsync));
            builder.Services.AddSingleton<OfficialContentService>();
            builder.Services.AddSingleton<AppShell>();
            builder.Services.AddTransient<OnboardingViewModel>();
            builder.Services.AddTransient<OnboardingPage>();
            builder.Services.AddTransient<Func<OnboardingPage>>(sp => () => sp.GetRequiredService<OnboardingPage>());
            builder.Services.AddTransient<LoadingService>();
            // Une seule instance du catalogue, vue en lecture seule (ILibraryReader) par la plupart des écrans.
            builder.Services.AddSingleton<ILibraryService, LibraryService>();
            builder.Services.AddSingleton<ILibraryReader>(sp => sp.GetRequiredService<ILibraryService>());
            builder.Services.AddSingleton(WarriorPhotos.Store);
            // Copie de secours d'avant la dernière restauration : exclue de la sauvegarde Google d'Android
            // (Platforms/Android/Resources/xml/*backup*.xml).
            builder.Services.AddSingleton(sp => new MordheimLedgerApp.Core.Exchange.ExchangeService(sp.GetRequiredService<AppDatabase>(), WarriorPhotos.Store));
            builder.Services.AddSingleton(sp => new BackupService(sp.GetRequiredService<AppDatabase>(), WarriorPhotos.Store,
                Path.Combine(FileSystem.AppDataDirectory, "restore-undo" + BackupService.FileExtension)));
            builder.Services.AddSingleton<IWarbandService, WarbandService>();
            // Services Core de la Fin de partie (voir PostBattleServices) : transient, comme les ViewModels qui les reçoivent.
            builder.Services.AddTransient<IInjuryService, InjuryService>();
            builder.Services.AddTransient<IAdvancementService, AdvancementService>();
            builder.Services.AddTransient<IRosterChangeService, RosterChangeService>();
            builder.Services.AddTransient<IPostBattleSequenceService, PostBattleSequenceService>();
            builder.Services.AddTransient<IPostBattleTradingService, PostBattleTradingService>();
            builder.Services.AddTransient<IExplorationRewardService, ExplorationRewardService>();
            builder.Services.AddTransient<ILeaderSuccessionService, LeaderSuccessionService>();
            builder.Services.AddTransient<ISingleUseService, SingleUseService>();
            builder.Services.AddTransient<ISpellLearningService, SpellLearningService>();
            builder.Services.AddTransient<IWarriorDepartureService, WarriorDepartureService>();
            builder.Services.AddTransient<PostBattleServices>();
            builder.Services.AddTransient(sp => new EndOfGameLoader(sp.GetRequiredService<IWarbandService>(),
                sp.GetRequiredService<ILibraryReader>(), LocalizationService.Instance));
            builder.Services.AddSingleton<IDetailDialogService, DetailDialogService>();
            builder.Services.AddSingleton<SampleWarbandService>();
            builder.Services.AddSingleton<AppTourService>();
            builder.Services.AddTransient<WarbandListViewModel>();
            builder.Services.AddTransient<WarbandListPage>();
            builder.Services.AddTransient<WarbandDetailViewModel>();
            builder.Services.AddTransient<WarbandDetailPage>();
            // Partie connectée (v2, lot 4a) : une seule à la fois pour tout l'appareil.
            builder.Services.AddSingleton<LobbySession>();
#if ANDROID
            builder.Services.AddSingleton<IConnectedGameNotice, AndroidConnectedGameNotice>();
#else
            builder.Services.AddSingleton<IConnectedGameNotice, NoConnectedGameNotice>();
#endif
            builder.Services.AddSingleton<Components.LobbyBanner.LobbyBannerViewModel>();
            builder.Services.AddSingleton<ExchangePromptHost>();
            builder.Services.AddTransient<Features.Lobby.OpponentWarbandViewModel>();
            builder.Services.AddTransient<Features.Lobby.OpponentWarbandPage>();
            // Fin de partie : les dialogs de l'assistant partagent l'indicateur de chargement de la page (son voile le lie).
            builder.Services.AddTransient(sp =>
            {
                var loading = sp.GetRequiredService<LoadingService>();
                var dialogs = new MauiEndOfGameDialogs(loading, sp.GetRequiredService<IEquipmentPickerService>(),
                    sp.GetRequiredService<IDetailDialogService>(), sp.GetRequiredService<ISkillPickerService>(),
                    sp.GetRequiredService<ISpellPickerService>(), sp.GetRequiredService<ILibraryReader>(),
                    sp.GetRequiredService<IHiredSwordPickerService>(), sp.GetRequiredService<IDramatisPersonaPickerService>(),
                    sp.GetRequiredService<ISellEquipmentPickerService>(), sp.GetRequiredService<IMutationPickerService>());
                var lobby = sp.GetRequiredService<LobbySession>();
                var wizard = new EndOfGameWizardViewModel(LocalizationService.Instance, dialogs, new EndOfGameErrors(),
                    warbandId => new LobbyConnectedGame(lobby, warbandId), sp.GetRequiredService<EndOfGameLoader>().LoadAsync,
                    sp.GetRequiredService<IWarbandService>(), sp.GetRequiredService<PostBattleServices>());
                return new EndOfGamePage(wizard, loading);
            });
            builder.Services.AddTransient<SettingsViewModel>();
            builder.Services.AddTransient<SettingsPage>();
            builder.Services.AddTransient<WarbandArchetypeViewModel>();
            builder.Services.AddTransient<WarbandEditDialogViewModel>();
            builder.Services.AddTransient<WarbandArchetypeSelectorPage>();
            builder.Services.AddSingleton<IWarbandArchetypePickerNavigationService, WarbandArchetypePickerNavigationService>();
            builder.Services.AddSingleton<IWarbandArchetypePickerService, WarbandArchetypePickerService>();
            builder.Services.AddTransient<WarriorArchetypeSelectorViewModel>();
            builder.Services.AddTransient<WarriorArchetypeSelectorPage>();
            builder.Services.AddSingleton<IWarriorArchetypePickerNavigationService, WarriorArchetypePickerNavigationService>();
            builder.Services.AddSingleton<IWarriorArchetypePickerService, WarriorArchetypePickerService>();
            builder.Services.AddTransient<EquipmentItemViewModel>();
            builder.Services.AddTransient<EquipmentItemSelectorPage>();
            builder.Services.AddSingleton<IEquipmentPickerNavigationService, EquipmentPickerNavigationService>();
            builder.Services.AddSingleton<IEquipmentPickerService, EquipmentPickerService>();
            builder.Services.AddTransient<SkillViewModel>();
            builder.Services.AddTransient<SkillSelectorPage>();
            builder.Services.AddSingleton<ISkillPickerNavigationService, SkillPickerNavigationService>();
            builder.Services.AddSingleton<ISkillPickerService, SkillPickerService>();
            builder.Services.AddTransient<InjuryViewModel>();
            builder.Services.AddTransient<InjurySelectorPage>();
            builder.Services.AddSingleton<IInjuryPickerNavigationService, InjuryPickerNavigationService>();
            builder.Services.AddSingleton<IInjuryPickerService, InjuryPickerService>();
            builder.Services.AddTransient<SpellViewModel>();
            builder.Services.AddTransient<SpellSelectorPage>();
            builder.Services.AddSingleton<ISpellPickerNavigationService, SpellPickerNavigationService>();
            builder.Services.AddSingleton<ISpellPickerService, SpellPickerService>();
            builder.Services.AddTransient<SpecialRuleViewModel>();
            builder.Services.AddTransient<SpecialRuleSelectorPage>();
            builder.Services.AddSingleton<ISpecialRulePickerNavigationService, SpecialRulePickerNavigationService>();
            builder.Services.AddSingleton<ISpecialRulePickerService, SpecialRulePickerService>();
            builder.Services.AddTransient<MutationViewModel>();
            builder.Services.AddTransient<MutationSelectorPage>();
            builder.Services.AddSingleton<IMutationPickerNavigationService, MutationPickerNavigationService>();
            builder.Services.AddSingleton<IMutationPickerService, MutationPickerService>();
            builder.Services.AddTransient<HiredSwordViewModel>();
            builder.Services.AddTransient<HiredSwordSelectorPage>();
            builder.Services.AddSingleton<IHiredSwordPickerNavigationService, HiredSwordPickerNavigationService>();
            builder.Services.AddSingleton<IHiredSwordPickerService, HiredSwordPickerService>();
            builder.Services.AddTransient<DramatisPersonaViewModel>();
            builder.Services.AddTransient<DramatisPersonaSelectorPage>();
            builder.Services.AddSingleton<IDramatisPersonaPickerNavigationService, DramatisPersonaPickerNavigationService>();
            builder.Services.AddSingleton<IDramatisPersonaPickerService, DramatisPersonaPickerService>();
            builder.Services.AddSingleton<ISellEquipmentPickerNavigationService, SellEquipmentPickerNavigationService>();
            builder.Services.AddSingleton<ISellEquipmentPickerService, SellEquipmentPickerService>();
            builder.Services.AddTransient<MagicSchoolViewModel>();
            builder.Services.AddTransient<MagicSchoolSelectorPage>();
            builder.Services.AddTransient<MagicSchoolListPage>();
            builder.Services.AddSingleton<IMagicSchoolPickerNavigationService, MagicSchoolPickerNavigationService>();
            builder.Services.AddSingleton<IMagicSchoolPickerService, MagicSchoolPickerService>();
            builder.Services.AddTransient<RaceViewModel>();
            builder.Services.AddTransient<RaceSectionViewModel>();
            builder.Services.AddTransient<RacialProfileViewModel>();
            builder.Services.AddTransient<LibraryViewModel>();
            builder.Services.AddTransient<LibraryPage>();

#if DEBUG
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }

        /// <summary>Premier lancement (dbPath n'existe pas encore) : copie la base déjà entièrement
        /// seedée embarquée comme asset (Resources/Raw/seed.db3, régénérée à chaque build depuis
        /// Data/SeedData/*.json tant qu'un JSON a changé - voir MordheimLedgerApp.csproj/
        /// GenerateSeedDatabase et Tools/DbSeedGenerator) plutôt que de laisser AppDatabase rejouer les
        /// ~22 passes de seed JSON->SQLite à froid sur l'appareil. AppDatabase garde son garde-fou "table
        /// vide -> seed" (InitializeAsync) totalement inchangé : la base copiée n'étant plus vide, il ne
        /// se déclenche simplement jamais après un premier lancement. Lancements suivants (dbPath existe
        /// déjà, campagnes/contenu personnalisé de l'utilisateur dedans) : no-op immédiat.
        /// GetAwaiter().GetResult() volontaire ici (avant tout dispatcher UI, un seul blocage au tout
        /// premier lancement) - CreateMauiApp() elle-même n'est pas async côté framework.</summary>
        private static void EnsureDatabaseFileExists()
        {
            if (File.Exists(dbPath)) return;

            using var source = FileSystem.OpenAppPackageFileAsync("seed.db3").GetAwaiter().GetResult();
            using var destination = File.Create(dbPath);
            source.CopyTo(destination);
        }

#if ANDROID
        private static void TintTextField(Android.Widget.EditText field)
        {
            var accent = Services.ThemeService.Instance.CurrentAccent;
            var rest = Application.Current?.Resources.TryGetValue("AppText", out var text) == true && text is Color c ? c : accent;
            var accentNative = Microsoft.Maui.Platform.ColorExtensions.ToPlatform(accent);
            var tint = new Android.Content.Res.ColorStateList(
                [[Android.Resource.Attribute.StateFocused], []],
                [accentNative, Microsoft.Maui.Platform.ColorExtensions.ToPlatform(rest)]);

            // MAUI pose BackgroundColor (Transparent, voir le style Entry) en calque de couleur par-dessus le
            // soulignement natif : teinter tout le fond remplirait le champ. Seuls les calques qui ne sont pas
            // une couleur unie (le soulignement) reçoivent la teinte.
            if (field.Background is Android.Graphics.Drawables.LayerDrawable layers)
            {
                for (var i = 0; i < layers.NumberOfLayers; i++)
                    if (layers.GetDrawable(i) is { } layer and not Android.Graphics.Drawables.ColorDrawable)
                        layer.SetTintList(tint);
            }
            else if (field.Background is not Android.Graphics.Drawables.ColorDrawable)
                field.Background?.SetTintList(tint);

            if (OperatingSystem.IsAndroidVersionAtLeast(29))
                field.TextCursorDrawable?.SetTint(accentNative);
        }
#endif
    }
}
