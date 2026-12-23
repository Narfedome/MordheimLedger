using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace MordheimLedgerApp.UITests;

/// <summary>Parcours complets sur l'appli Android, chacun depuis une installation neuve (voir AppSession).</summary>
public class WarbandScenarios
{
    /// <summary>Accueil passé en « Partir de zéro », bande de Reiklanders créée par l'assistant (Capitaine,
    /// Champion, Guerrier), puis présente dans la liste.</summary>
    [E2EFact]
    public void CreateWarband_FromAnEmptyInstall()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);

            StartWarband(app, "Bande E2E", "Reiklander");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            Assert.True(plus.Count >= 4, "Recrues Reiklander introuvables");
            plus[0].Click(); // Capitaine
            plus[1].Click(); // Champion
            plus[3].Click(); // Guerrier

            // Équipement, noms, Francs-Tireurs, récap : Suivant jusqu'à Créer.
            for (var i = 0; i < 10 && app.Exists("FormPrimaryButton"); i++)
            {
                app.Tap("FormPrimaryButton");
                AppSession.Pause(1200);
            }

            Assert.False(app.Exists("FormPrimaryButton"), "L'assistant de création ne s'est pas fermé");
            app.WaitForText(20, "Bande E2E");
        }
        catch
        {
            app.Screenshot(nameof(CreateWarband_FromAnEmptyInstall));
            throw;
        }
    }

    /// <summary>Support #5 : « + » du sélecteur d'équipement pendant la création d'une bande. Le formulaire s'ouvre
    /// par-dessus le sélecteur ; Annuler puis Enregistrer rendent chacun la main au sélecteur, et l'objet créé est
    /// coché, prêt à être ajouté à la recrue.</summary>
    [E2EFact]
    public void CreateEquipmentItem_FromThePicker_ReturnsToTheWarband()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);
            StartWarband(app, "Bande E2E", "Reiklander");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            foreach (var index in new[] { 0, 1, 3 }) plus[index].Click(); // Capitaine, Champion, Guerrier : minimum de 3
            app.Tap("FormPrimaryButton"); // → Équipement
            AppSession.Pause(1200);

            app.Tap("RecruitAddEquipmentButton");
            app.Tap("PickerCreateButton");
            app.WaitFor("EquipmentNameEntry");
            app.All("FormSecondaryButton").Last().Click(); // Annuler, rien de saisi : pas de confirmation
            AppSession.Pause(1500);
            Assert.False(app.Exists("EquipmentNameEntry"), "Annuler ne ferme pas le formulaire");

            app.Tap("PickerCreateButton");
            app.Type("EquipmentNameEntry", "Objet E2E");
            app.All("FormPrimaryButton").Last().Click();
            AppSession.Pause(2000);
            Assert.False(app.Exists("EquipmentNameEntry"), "Enregistrer ne ferme pas le formulaire");

            app.Tap("PickerConfirmButton");
            app.WaitFor("RecruitAddEquipmentButton");
            app.WaitForText(20, "Objet E2E");
        }
        catch
        {
            app.Screenshot(nameof(CreateEquipmentItem_FromThePicker_ReturnsToTheWarband));
            throw;
        }
    }

    /// <summary>« + » du sélecteur d'équipement avec un objet déjà coché : l'objet créé s'ajoute au choix, il ne le
    /// remplace pas.</summary>
    [E2EFact]
    public void CreateEquipmentItem_KeepsTheItemsAlreadyTicked()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);
            StartWarband(app, "Bande E2E", "Reiklander");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            foreach (var index in new[] { 0, 3, 3 }) plus[index].Click(); // Capitaine 60, Guerrier 2 x 25
            app.Tap("FormPrimaryButton"); // → Équipement
            app.WaitForText(20, "390");

            app.Tap("RecruitAddEquipmentButton"); // le Capitaine
            app.WaitForText(20, "Dague", "Dagger");
            var increment = By.XPath("(//*[contains(@text,'Dagger') or contains(@text,'Dague')]/following::*[contains(@resource-id,'PickerIncrementButton')])[1]");
            app.Driver.FindElement(increment).Click();
            app.Driver.FindElement(increment).Click(); // la première gratuite, la seconde 2 CO
            app.WaitForText(20, "388");

            app.Tap("PickerCreateButton");
            app.Type("EquipmentNameEntry", "Objet E2E");
            app.All("FormPrimaryButton").Last().Click();
            AppSession.Pause(2000);
            app.WaitForText(20, "388");

            app.Tap("PickerConfirmButton");
            app.WaitFor("RecruitAddEquipmentButton");
            app.WaitForText(20, "Objet E2E");
            app.WaitForText(20, "388");
        }
        catch
        {
            app.Screenshot(nameof(CreateEquipmentItem_KeepsTheItemsAlreadyTicked));
            throw;
        }
    }

    /// <summary>« + » du sélecteur de Francs-Tireurs pendant la création d'une bande : celui déjà coché et celui qui
    /// vient d'être créé sont tous les deux engagés.</summary>
    [E2EFact]
    public void CreateHiredSword_IsHiredWithTheOnesAlreadyTicked()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);
            StartWarband(app, "Bande E2E", "Reiklander");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            foreach (var index in new[] { 0, 3, 3 }) plus[index].Click(); // Capitaine 60, Guerrier 2 x 25
            for (var i = 0; i < 3; i++) // → Équipement, Noms, Francs-Tireurs
            {
                app.Tap("FormPrimaryButton");
                AppSession.Pause(1200);
            }

            app.WaitFor("HiredSwordChips").FindElements(By.XPath(".//*[@clickable='true']")).Last().Click();
            app.WaitForText(20, "Gladiat", "Pit Fighter").Click(); // 30 CO
            app.Tap("PickerCreateButton");
            app.Type("HiredSwordNameEntry", "Tireur E2E");
            app.All("FormPrimaryButton").Last().Click();
            AppSession.Pause(2000);

            app.Tap("PickerConfirmButton");
            app.WaitFor("HiredSwordChips");
            app.WaitForText(20, "Tireur E2E");
            app.WaitForText(20, "Gladiat", "Pit Fighter");
            app.WaitForText(20, "360");
        }
        catch
        {
            app.Screenshot(nameof(CreateHiredSword_IsHiredWithTheOnesAlreadyTicked));
            throw;
        }
    }

    /// <summary>Support #6 : un groupe de deux Guerriers prend deux dagues par modèle ; la première est gratuite, la
    /// deuxième coûte 2 CO à chacun.</summary>
    [E2EFact]
    public void HenchmanGroup_CanBuyTwoDaggersPerModel()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);
            StartWarband(app, "Bande E2E", "Reiklander");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            foreach (var index in new[] { 0, 3, 3 }) plus[index].Click(); // Capitaine 60, Guerrier 2 x 25
            app.Tap("FormPrimaryButton"); // → Équipement
            app.WaitForText(20, "390");

            app.All("RecruitAddEquipmentButton").Last().Click(); // le groupe, sous le Capitaine
            app.WaitForText(20, "Dague", "Dagger");
            var increment = By.XPath("(//*[contains(@text,'Dagger') or contains(@text,'Dague')]/following::*[contains(@resource-id,'PickerIncrementButton')])[1]");
            app.Driver.FindElement(increment).Click();
            app.Driver.FindElement(increment).Click();
            app.WaitForText(20, "2 × 2");
            app.Tap("PickerConfirmButton");
            app.WaitForText(20, "386");
        }
        catch
        {
            app.Screenshot(nameof(HenchmanGroup_CanBuyTwoDaggersPerModel));
            throw;
        }
    }

    /// <summary>Support #7 : la première mutation d'un Mutant est au prix indiqué, les suivantes au double, y compris
    /// celles ajoutées en rouvrant le sélecteur.</summary>
    [E2EFact]
    public void Mutant_SecondAndLaterMutations_CostDouble()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: false);
            StartWarband(app, "Culte E2E", "Culte des Poss", "Cult of the Poss");
            app.WaitFor("RecruitIncrementButton");
            var plus = app.All("RecruitIncrementButton").ToList();
            foreach (var index in new[] { 0, 2, 3 }) plus[index].Click(); // Magister 70, Mutant 25, Âme Noire 35
            app.Tap("FormPrimaryButton"); // → Équipement
            app.WaitForText(20, "370");

            app.WaitForText(20, "Mutations").Click();
            app.Tap("RecruitAddMutationButton");
            app.WaitForText(20, "Pince", "Great Claw").Click(); // 50
            app.WaitForText(20, "Sabots", "Cloven Hoofs").Click(); // 40, au double : 80
            app.WaitForText(20, "240");
            app.Tap("PickerConfirmButton");
            app.WaitFor("RecruitAddMutationButton");
            app.WaitForText(20, "240");

            app.Tap("RecruitAddMutationButton");
            app.WaitForText(20, "Âme démon", "Daemon Soul").Click(); // 20, au double : 40
            app.WaitForText(20, "200");
            app.Tap("PickerConfirmButton");
            app.WaitFor("RecruitAddMutationButton");
            app.WaitForText(20, "200");
        }
        catch
        {
            app.Screenshot(nameof(Mutant_SecondAndLaterMutations_CostDouble));
            throw;
        }
    }

    /// <summary>Bande d'exemple chargée à l'accueil, partie lancée puis Fin de partie jouée jusqu'au bout (dés
    /// d'Exploration sans double, autres jets lancés par l'appli), et une entrée « Victoire » dans l'Historique.</summary>
    [E2EFact]
    public void PlayAGame_OnTheSampleWarband()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: true);

            // Ligne de la bande d'exemple : zone « Jouer ».
            app.WaitForText(30, "Jouer", "Play").Click();
            app.Tap("StartGameButton");
            // v2 : « Lancer la partie » propose d'abord une partie seule ou connectée.
            app.WaitForText(20, "Partie seule", "Solo game").Click();
            app.Tap("StartGameConfirmButton");
            AppSession.Pause();
            app.Tap("EndOfGameButton");
            AppSession.Pause(1500);

            var steps = 0;
            while (app.Exists("FormPrimaryButton"))
            {
                Assert.True(++steps < 60, "La Fin de partie ne se termine pas");
                FillRolls(app);
                app.Tap("FormPrimaryButton");
                AppSession.Pause(1200);
            }

            app.Tap("HistoryTabButton");
            app.WaitForText(20, "Victoire", "Victory");
        }
        catch
        {
            app.Screenshot(nameof(PlayAGame_OnTheSampleWarband));
            throw;
        }
    }

    /// <summary>1.6 : valeur adverse au début de partie, nom du scénario, Capitaine mis hors de combat et tué (D66 = 11),
    /// étape « Nouveau chef » avec un Héros pré-coché, puis l'Historique annonce le scénario et le nouveau chef.</summary>
    [E2EFact]
    public void LeaderDies_NewLeaderTakesCommand()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: true);

            app.WaitForText(30, "Jouer", "Play").Click();
            app.Tap("StartGameButton");
            // v2 : « Lancer la partie » propose d'abord une partie seule ou connectée.
            app.WaitForText(20, "Partie seule", "Solo game").Click();
            app.Type("OpponentRatingEntry", "300");
            app.HideKeyboard();
            app.Tap("StartGameConfirmButton");
            AppSession.Pause();
            app.Tap("EndOfGameButton");
            AppSession.Pause(1500);

            // Étape Résultat : scénario en saisie libre.
            app.Type("ScenarioNameEntry", "Combat de rue");
            app.HideKeyboard();

            var steps = 0;
            var captainOutOfAction = false;
            var captainKilled = false;
            var sawLeaderStep = false;
            while (app.Exists("FormPrimaryButton"))
            {
                Assert.True(++steps < 60, "La Fin de partie ne se termine pas");

                if (!captainOutOfAction && app.Exists("OutOfActionCheckBox"))
                {
                    // Le chef est toujours la première ligne (ordre Chef, Héros, groupes).
                    app.All("OutOfActionCheckBox").First().Click();
                    captainOutOfAction = true;
                }
                else if (captainOutOfAction && !captainKilled && app.Exists("InjuryRollEntry"))
                {
                    app.Type("InjuryRollEntry", "11");
                    app.HideKeyboard();
                    captainKilled = true;
                }
                else if (app.Exists("LeaderCandidateButton"))
                {
                    // Le Héros que désigne le livre est pré-coché : rien à toucher.
                    sawLeaderStep = true;
                }
                else
                {
                    FillRolls(app);
                }

                app.Tap("FormPrimaryButton");
                AppSession.Pause(1200);
            }

            Assert.True(captainKilled, "Le Capitaine n'a pas pu être tué");
            Assert.True(sawLeaderStep, "L'étape Nouveau chef n'est pas apparue");
            app.Tap("HistoryTabButton");
            app.WaitForText(20, "Combat de rue");
            app.WaitForText(20, "prend la tête de la bande", "takes command of the warband");
        }
        catch
        {
            app.Screenshot(nameof(LeaderDies_NewLeaderTakesCommand));
            throw;
        }
    }

    /// <summary>1.6 : l'onglet « Archivées » existe sur la liste des bandes et reste vide sur une installation neuve.</summary>
    [E2EFact]
    public void ArchivedTab_IsEmptyOnAFreshInstall()
    {
        using var app = new AppSession();
        try
        {
            FinishOnboarding(app, loadSample: true);
            app.Tap("ArchivedWarbandsTab");
            app.WaitForText(20, "Aucune bande archivée", "No archived warband");
            app.Tap("ActiveWarbandsTab");
            app.WaitForText(20, "Jouer", "Play");
        }
        catch
        {
            app.Screenshot(nameof(ArchivedTab_IsEmptyOnAFreshInstall));
            throw;
        }
    }

    /// <summary>Dés d'Exploration : 1, 2, 3... (jamais de double, donc pas d'issue à choisir) ; les autres jets de
    /// l'étape sont lancés par leur bouton dé.</summary>
    private static void FillEmpty(List<IWebElement> entries, string value)
    {
        foreach (var entry in entries)
        {
            if (int.TryParse(entry.Text, out _)) continue;
            entry.Click();
            entry.SendKeys(value);
        }
    }

    private static void FillRolls(AppSession app)
    {
        var dice = app.All("ExplorationDieEntry").ToList();
        for (var i = 0; i < dice.Count; i++)
        {
            if (!string.IsNullOrEmpty(dice[i].Text) && int.TryParse(dice[i].Text, out _)) continue;
            dice[i].Click();
            dice[i].SendKeys(((i % 6) + 1).ToString());
        }
        if (dice.Count > 0)
        {
            app.HideKeyboard();
            return;
        }

        // Progressions : un jet au hasard peut tomber sur « Compétence », qui attend un choix dans un sélecteur et
        // bloquerait le test. 8 donne une avancée sans choix (Héros : 1D6 Initiative/Commandement ; groupe : Initiative).
        var advances = app.All("AdvanceRollEntry").Where(e => e.Displayed).ToList();
        if (advances.Count > 0)
        {
            FillEmpty(advances, "8");
            FillEmpty(app.All("AdvanceSubRollEntry").Where(e => e.Displayed).ToList(), "3");
            app.HideKeyboard();
            return;
        }

        foreach (var roll in app.All("AutoRollButton"))
        {
            try { roll.Click(); } catch (StaleElementReferenceException) { /* l'étape s'est redessinée */ }
        }
    }

    /// <summary>Assistant de création : nom et type de bande saisis, arrêté à l'étape Guerriers.</summary>
    private static void StartWarband(AppSession app, string name, params string[] type)
    {
        app.Tap("AddWarbandButton");
        app.Type("WarbandNameEntry", name);

        // « + » de la puce Type de bande : dernier élément tapable de la puce.
        var typeChip = app.WaitFor("WarbandTypeChip");
        typeChip.FindElements(By.XPath(".//*[@clickable='true']")).Last().Click();
        app.WaitForText(20, type).Click();
        app.Tap("PickerConfirmButton");
        AppSession.Pause();

        app.Tap("FormPrimaryButton"); // → Guerriers
        AppSession.Pause();
    }

    private static void FinishOnboarding(AppSession app, bool loadSample)
    {
        var target = loadSample ? "OnboardingLoadSampleButton" : "OnboardingStartEmptyButton";
        app.WaitFor("OnboardingNextButton", 60);
        for (var i = 0; i < 8 && !app.Exists(target); i++)
        {
            app.Tap("OnboardingNextButton");
            AppSession.Pause(600);
        }
        app.Tap(target);
        AppSession.Pause(2000);
    }
}
