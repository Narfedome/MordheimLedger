using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Presentation.EndOfGame.Save;
using MordheimLedgerApp.Presentation.EndOfGame.Steps;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;
using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Étape Nouveau chef et recrutement d'un chef. Gunther, le Capitaine, meurt pendant la partie ; Karl (Cd 7) et les Héros
/// ajoutés par le test peuvent lui succéder.</summary>
public partial class RecruitmentStepsViewModelTests
{
    private const string BookRule = "Choisissez le Héros qui prend la tête de la bande. Le livre désigne celui qui a le meilleur Commandement, puis le plus d'XP, puis un D6 : il est pré-coché.";

    private readonly WarriorOutcomeRow _gunther = Row(new Warrior { Id = 3, Name = "Gunther", IsHero = true, IsLeader = true, WarriorArchetypeId = 30, Leadership = 8 });

    /// <summary>Un Héros de plus, engagé dans la bataille.</summary>
    private WarriorOutcomeRow AddHero(int id, string name, int leadership, int experience = 0, int? archetypeId = null)
    {
        var row = Row(new Warrior { Id = id, Name = name, IsHero = true, Leadership = leadership, Experience = experience, WarriorArchetypeId = archetypeId ?? Mutant.Id });
        _rows.Add(row);
        return row;
    }

    /// <summary>La bande dont le chef vient de mourir ; le type Capitaine ne se rachète pas, sauf mention contraire.</summary>
    private RecruitmentStepsViewModel OpenWithDeadLeader(bool rehirable = false)
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Capitaine", Cost = 60, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = rehirable });
        _karl.Warrior.Leadership = 7;
        _rows.Insert(0, _gunther);
        _gunther.IsKilledInDuel = true;
        _roster.LeaderDeadThisGame = _gunther.Warrior;
        var vm = Open();
        vm.BuildLeaderCandidates();
        return vm;
    }

    /// <summary>Retour en arrière : le chef a finalement survécu.</summary>
    private void ReviveLeader()
    {
        _gunther.IsKilledInDuel = false;
        _roster.LeaderDeadThisGame = null;
        _roster.SurvivingLeader = _gunther.Warrior;
    }

    /// <summary>Ce que les autres groupes changent d'un guerrier du brouillon.</summary>
    private void Project(DraftStage stage, int warriorId, Func<WarriorDraft, WarriorDraft> change) =>
        _session.Register(new DelegateDraftContributor(stage, draft => draft.UpdateWarrior(warriorId, change)));

    /// <summary>Un Lancier promu Héros pendant cette Fin de partie, avec son profil et son XP du brouillon (Id provisoire).</summary>
    private WarriorOutcomeRow Promote(RecruitmentStepsViewModel vm, string name, int leadership, int experience)
    {
        var row = Row(new Warrior { Name = name, IsHero = true, Leadership = 7, WarriorArchetypeId = Spearman.Id });
        _roster.PromotedHeroRows.Add(row);
        var draftId = _roster.PromotedDraftIds[row] = -_roster.PromotedHeroRows.Count;
        var hero = WarriorDraft.From(new Warrior { Id = draftId, Name = name, IsHero = true, Leadership = leadership, Experience = experience, WarriorArchetypeId = Spearman.Id });
        _session.Register(new DelegateDraftContributor(DraftStage.AfterExperience, draft => draft.Warriors.Add(hero)));
        vm.BuildLeaderCandidates();
        return row;
    }

    private static LeaderCandidateRow CandidateOf(RecruitmentStepsViewModel vm, string name) => vm.LeaderCandidates.Single(c => c.Name == name);

    private static string? Selected(RecruitmentStepsViewModel vm) => vm.LeaderCandidates.SingleOrDefault(c => c.IsSelected)?.Name;

    private static string? Proposed(RecruitmentStepsViewModel vm) => vm.LeaderCandidates.SingleOrDefault(c => c.IsProposed)?.Name;

    // --- Candidats et proposition -----------------------------------------------------------------------------------------

    /// <summary>Ilse et Otto ont le meilleur Commandement ; Otto passe devant avec l'XP de la bataille et de l'Exploration. Ni le
    /// mort, ni les Hommes de main, ni un Franc-Tireur ne sont candidats ; un malade l'est.</summary>
    [Fact]
    public void LeaderDead_SuccessionStep_PrecheckedByLeadershipThenXp()
    {
        AddHero(4, "Ilse", leadership: 8, experience: 10);
        var otto = AddHero(5, "Otto", leadership: 8, experience: 8);
        otto.ExperienceGainedText = "2";
        _rows.Add(Row(new Warrior { Id = 6, Name = "Ogre", IsHero = true, HiredSwordId = 4, Leadership = 9 }));
        _roster.ActiveWarriors.Add(new Warrior { Id = 9, Name = "Anna", IsHero = true, Leadership = 6, Experience = 30, Status = WarriorStatus.Sick });

        var vm = OpenWithDeadLeader();
        Project(DraftStage.AfterExploration, otto.Warrior.Id, w => w with { Experience = w.Experience + 1 });
        vm.BuildLeaderCandidates();

        Assert.True(vm.NeedsLeaderSuccession);
        Assert.Equal([("Anna", 30), ("Karl", 0), ("Ilse", 10), ("Otto", 11)], vm.LeaderCandidates.Select(c => (c.Name, c.Experience)));
        Assert.All(vm.LeaderCandidates, c => Assert.Equal("Type", c.RoleName));
        Assert.Equal(("Otto", "Otto"), (Proposed(vm), Selected(vm)));
        Assert.Same(otto.Warrior, vm.NewLeader);
        Assert.Equal($"Mort au combat : Gunther (Capitaine). {BookRule}", vm.LeaderSuccessionIntro);
        Assert.Equal("Otto reçoit : Chef.", vm.LeaderGainsText);
        Assert.Equal("Le livre interdit de recruter un nouveau chef (Capitaine) : le recrutement l'affichera en ambre.", vm.LeaderNoHireNote);
        Assert.Equal((true, false, false, false), (vm.HasSelectedLeader, vm.ShowLeaderTie, vm.HasLeaderOffProposal, vm.HasLeaderCollapse));
        Assert.Equal((string.Empty, string.Empty), (vm.LeaderTieText, vm.LeaderCollapseText));
    }

    [Fact]
    public void LeaderAlive_NoSuccession()
    {
        var vm = OpenWithDeadLeader();

        ReviveLeader();

        Assert.False(vm.NeedsLeaderSuccession);
        Assert.Null(vm.NewLeader);
    }

    /// <summary>Une bande déjà sans chef avant la partie en désigne un ; une bande sans type Chef, jamais.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoLeaderBeforeTheGame_SuccessionOnlyWithALeaderType(bool hasLeaderType)
    {
        if (hasLeaderType) _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Capitaine", IsHero = true, IsLeader = true });

        var vm = Open();
        vm.BuildLeaderCandidates();

        Assert.Equal(hasLeaderType, vm.NeedsLeaderSuccession);
        Assert.Equal($"La bande n'a plus de chef. {BookRule}", vm.LeaderSuccessionIntro);
    }

    /// <summary>Un promu de la partie prend la tête s'il a le meilleur Commandement, son jet de progression compris ; dévoré dans la Fosse, il n'est plus candidat.</summary>
    [Fact]
    public void PromotedThisGame_IsACandidate()
    {
        var vm = OpenWithDeadLeader();
        Assert.Equal("Karl", Selected(vm));

        var hans = Promote(vm, "Hans", leadership: 8, experience: 6);

        Assert.Equal(("Hans", "Hans", "Cd 8", 6), (Proposed(vm), Selected(vm), CandidateOf(vm, "Hans").LeadershipText, CandidateOf(vm, "Hans").Experience));
        Assert.Equal("Type · promu cette partie · proposé", CandidateOf(vm, "Hans").SubtitleText);

        hans.IsKilledByExploration = true;
        vm.BuildLeaderCandidates();

        Assert.Equal(["Karl"], vm.LeaderCandidates.Select(c => c.Name));
        Assert.Equal("Karl", Selected(vm));
    }

    /// <summary>Deux Lanciers promus sous le même nom, lignes refaites dans un autre ordre : chacun garde son Commandement et son
    /// XP.</summary>
    [Fact]
    public void PromotedNamesakes_KeepTheirOwnValues()
    {
        var vm = OpenWithDeadLeader();
        var first = Promote(vm, "Hans", leadership: 6, experience: 2);
        var second = Promote(vm, "Hans", leadership: 8, experience: 5);
        _roster.PromotedHeroRows.Reverse();

        vm.BuildLeaderCandidates();

        Assert.Equal([(_karl.Warrior, 7, 0), (second.Warrior, 8, 5), (first.Warrior, 6, 2)], vm.LeaderCandidates.Select(c => (c.Warrior, c.Leadership, c.Experience)));
    }

    /// <summary>Morts-Vivants : le Nécromancien prend la tête, quel que soit le Commandement des autres.</summary>
    [Fact]
    public void DesignatedSuccessor_WinsOverABetterHero()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 31, Name = "Nécromancien", IsHero = true, IsDesignatedSuccessor = true });
        AddHero(4, "Volkmar", leadership: 6, archetypeId: 31);

        var vm = OpenWithDeadLeader();

        Assert.Equal(("Volkmar", "Volkmar"), (Proposed(vm), Selected(vm)));
        Assert.Equal("Type · successeur imposé", CandidateOf(vm, "Volkmar").SubtitleText);
        Assert.Equal("Mort au combat : Gunther (Capitaine). Choisissez le Héros qui prend la tête de la bande. Le livre impose le successeur désigné, quels que soient le Commandement et l'XP des autres : il est pré-coché.",
            vm.LeaderSuccessionIntro);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Karl"));

        Assert.Equal("Le livre impose Volkmar. Karl prend la tête de la bande à sa place.", vm.LeaderOffProposalText);
    }

    /// <summary>Karl gagne +1 Cd dans cette Fin de partie (progression) et passe devant Ilse.</summary>
    [Fact]
    public void Candidates_WithTheLeadershipGainedThisGame()
    {
        AddHero(4, "Ilse", leadership: 7, experience: 10);
        var vm = OpenWithDeadLeader();
        Assert.Equal("Ilse", Selected(vm));

        Project(DraftStage.AfterExperience, _karl.Warrior.Id, w => w with { Profile = w.Profile with { Leadership = 8 } });
        vm.BuildLeaderCandidates();

        Assert.Equal(("Karl", "Cd 8"), (Proposed(vm), CandidateOf(vm, "Karl").LeadershipText));
        Assert.Equal(("Karl", string.Empty), (Selected(vm), vm.LeaderOffProposalText));
    }

    /// <summary>Le joueur a touché lui-même le Héros déjà pré-coché : c'est un choix, gardé quand la proposition change.</summary>
    [Fact]
    public void ChoiceOfTheProposed_IsKeptWhenTheProposalChanges()
    {
        AddHero(4, "Ilse", leadership: 7, experience: 10);
        var vm = OpenWithDeadLeader();
        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Ilse"));

        Project(DraftStage.AfterExperience, _karl.Warrior.Id, w => w with { Profile = w.Profile with { Leadership = 8 } });
        vm.BuildLeaderCandidates();

        Assert.Equal(("Karl", "Ilse"), (Proposed(vm), Selected(vm)));
    }

    /// <summary>Survie Miraculeuse (66) : +1 XP, qui départage.</summary>
    [Fact]
    public void Candidates_WithTheExperienceOfAnInjury()
    {
        var ilse = AddHero(4, "Ilse", leadership: 7);
        ilse.IsOutOfAction = true;
        ilse.ManualRoll = "66";

        var vm = OpenWithDeadLeader();

        Assert.Equal(("Ilse", 1), (Proposed(vm), CandidateOf(vm, "Ilse").Experience));
    }

    /// <summary>Un Héros renvoyé, ou que ses Blessures retirent du jeu, quitte la bande : il n'en prend pas la tête.</summary>
    [Fact]
    public void Candidates_WithoutThoseLeavingTheWarband()
    {
        AddHero(4, "Ilse", leadership: 9).IsDismissed = true;
        AddHero(5, "Otto", leadership: 9);
        var vm = OpenWithDeadLeader();
        Project(DraftStage.AfterInjuries, 5, w => w with { Status = WarriorStatus.Retired });

        vm.BuildLeaderCandidates();

        Assert.Equal(["Karl"], vm.LeaderCandidates.Select(c => c.Name));
    }

    // --- Égalité et choix ---------------------------------------------------------------------------------------------------

    /// <summary>Karl et Ilse à égalité, Otto non : personne n'est pré-coché avant les D6, puis le meilleur jet l'est.</summary>
    [Fact]
    public void Tie_BrokenByTheDie()
    {
        AddHero(4, "Ilse", leadership: 7);
        AddHero(5, "Otto", leadership: 6);
        var vm = OpenWithDeadLeader();
        Assert.True(vm.ShowLeaderTie);
        Assert.Equal("Karl, Ilse sont à égalité de Commandement et d'XP. Départagez-les au D6, ou choisissez directement.", vm.LeaderTieText);
        Assert.Equal((null, null, false, string.Empty), (Proposed(vm), Selected(vm), vm.HasSelectedLeader, vm.LeaderGainsText));

        vm.RollLeaderTieCommand.Execute(null);

        var (karl, ilse) = (int.Parse(CandidateOf(vm, "Karl").TieRoll), int.Parse(CandidateOf(vm, "Ilse").TieRoll));
        Assert.InRange(karl, 1, 6);
        Assert.InRange(ilse, 1, 6);
        Assert.NotEqual(karl, ilse);
        var winner = karl > ilse ? "Karl" : "Ilse";
        Assert.Equal((winner, winner), (Proposed(vm), Selected(vm)));
        Assert.False(CandidateOf(vm, "Otto").HasTieRoll);

        var rolls = vm.LeaderCandidates.Select(c => c.TieRoll).ToList();
        vm.BuildLeaderCandidates();

        Assert.Equal(rolls, vm.LeaderCandidates.Select(c => c.TieRoll));
        Assert.Equal((winner, winner), (Proposed(vm), Selected(vm)));
    }

    [Fact]
    public void RollLeaderTie_WithoutATie_DoesNothing()
    {
        var vm = OpenWithDeadLeader();

        vm.RollLeaderTieCommand.Execute(null);

        Assert.False(CandidateOf(vm, "Karl").HasTieRoll);
    }

    /// <summary>Un autre Héros que celui du livre : message ambre, et le choix reste après un aller-retour ; il est ignoré
    /// tant que ce Héros n'est plus candidat, et reprend s'il le redevient.</summary>
    [Fact]
    public void ChoiceOffTheProposal_WarnsAndIsKept()
    {
        AddHero(4, "Ilse", leadership: 8, experience: 10);
        var vm = OpenWithDeadLeader();
        var log = new PropertyChangedLog(vm);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Karl"));

        Assert.True(vm.HasLeaderOffProposal);
        Assert.Equal("Ilse avait le meilleur Commandement (Cd 8, 10 XP). Karl prend la tête de la bande à sa place.", vm.LeaderOffProposalText);
        Assert.Equal("Karl reçoit : Chef.", vm.LeaderGainsText);
        string[] shown = [nameof(vm.LeaderOffProposalText), nameof(vm.HasLeaderOffProposal), nameof(vm.LeaderGainsText), nameof(vm.HasSelectedLeader)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));

        vm.BuildLeaderCandidates();
        Assert.Equal(("Ilse", "Karl"), (Proposed(vm), Selected(vm)));

        _karl.IsKilledByExploration = true;
        vm.BuildLeaderCandidates();
        Assert.Equal(("Ilse", "Ilse"), (Proposed(vm), Selected(vm)));

        _karl.IsKilledByExploration = false;
        vm.BuildLeaderCandidates();
        Assert.Equal(("Ilse", "Karl"), (Proposed(vm), Selected(vm)));
    }

    /// <summary>Le joueur avait choisi Otto, puis lance les dés : c'est le meilleur jet qui est coché.</summary>
    [Fact]
    public void RollLeaderTie_ReplacesAnEarlierChoice()
    {
        AddHero(4, "Ilse", leadership: 7);
        AddHero(5, "Otto", leadership: 6);
        var vm = OpenWithDeadLeader();
        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Otto"));

        vm.RollLeaderTieCommand.Execute(null);

        Assert.Contains(Selected(vm), new[] { "Karl", "Ilse" });
        Assert.Equal(Proposed(vm), Selected(vm));
    }

    /// <summary>Sœurs de Sigmar : le successeur apprend les Prières, sauf s'il lance déjà des sorts.</summary>
    [Fact]
    public void Successor_LearnsTheMagicOfTheWarband()
    {
        _warbandArchetype.SuccessorLearnsMagic = true;
        _warbandArchetype.MagicSchools = [new MagicSchool { Id = 1, Name = "Prières de Sigmar" }];
        _otherTypes.Add(new WarriorArchetype { Id = 32, Name = "Prieure", IsHero = true, IsSpellcaster = true });
        AddHero(4, "Ilse", leadership: 6, archetypeId: 32);
        var vm = OpenWithDeadLeader();

        Assert.Equal("Karl reçoit : Chef, Prières de Sigmar. À sa première progression, un sort ou une prière au choix au lieu de lancer les dés.", vm.LeaderGainsText);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Ilse"));

        Assert.Equal("Ilse reçoit : Chef.", vm.LeaderGainsText);
    }

    // --- Effondrement et archivage --------------------------------------------------------------------------------------------

    /// <summary>Aucun Héros vivant : la bande peut être archivée, choix annulable.</summary>
    [Fact]
    public void NoSuccessor_ArchiveChoice()
    {
        _karl.IsKilledInDuel = true;
        var vm = OpenWithDeadLeader();
        var log = new PropertyChangedLog(vm);

        Assert.Empty(vm.LeaderCandidates);
        Assert.True(vm.HasLeaderCollapse);
        Assert.Equal("Aucun Héros ne peut prendre la tête de la bande et le livre ne prévoit pas ce cas. Vous pouvez l'archiver (elle reste consultable), ou continuer sans chef : un Héros recruté ou promu pourra être désigné à la prochaine Fin de partie.",
            vm.LeaderCollapseText);
        Assert.Equal("Mort au combat : Gunther (Capitaine).", vm.LeaderSuccessionIntro);
        Assert.Equal((false, "Archiver la bande", string.Empty), (vm.ArchivesWarband, vm.ArchiveWarbandButtonText, vm.ArchiveWarbandNote));

        vm.ToggleArchiveWarbandCommand.Execute(null);

        Assert.Equal((true, "Ne pas archiver", "La bande sera archivée à Terminer."), (vm.ArchivesWarband, vm.ArchiveWarbandButtonText, vm.ArchiveWarbandNote));
        Assert.True(log.Raised(nameof(vm.ArchiveWarbandButtonText)));
        Assert.True(log.Raised(nameof(vm.ArchiveWarbandNote)));

        vm.ToggleArchiveWarbandCommand.Execute(null);

        Assert.False(vm.ArchivesWarband);
    }

    /// <summary>Morts-Vivants sans Nécromancien : la bande s'effondre, mais un Héros peut être désigné pour continuer.</summary>
    [Fact]
    public void NoDesignatedSuccessor_Collapses_ButAHeroCanCarryOn()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 31, Name = "Nécromancien", IsHero = true, IsDesignatedSuccessor = true });

        var vm = OpenWithDeadLeader();

        Assert.Equal("Sans Nécromancien, le livre dit que la bande s'effondre. Vous pouvez l'archiver (elle reste consultable), ou désigner un Héros pour continuer.",
            vm.LeaderCollapseText);
        Assert.Null(vm.NewLeader);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Karl"));

        Assert.Same(_karl.Warrior, vm.NewLeader);
        Assert.False(vm.HasLeaderOffProposal);
    }

    // --- Recrutement d'un chef ------------------------------------------------------------------------------------------------

    /// <summary>Ambre : jamais de nouveau chef, ou pas avant la prochaine partie s'il se rachète.</summary>
    [Theory]
    [InlineData(false, "Le livre interdit de recruter un nouveau chef (Capitaine) : à la mort du chef, un Héros de la bande prend sa place.")]
    [InlineData(true, "Le livre permet de racheter un Capitaine seulement après la prochaine partie.")]
    public void RecruitingALeader_AfterHisDeath_Warns(bool rehirable, string expected)
    {
        var vm = OpenWithDeadLeader(rehirable);
        Assert.False(vm.HasLeaderRecruitmentNotice);
        var log = new PropertyChangedLog(vm);

        RecruitHero(vm, _otherTypes[0]);

        Assert.True(vm.HasLeaderRecruitmentNotice);
        Assert.Equal(expected, vm.LeaderRecruitmentNoticeText);
        // Recruté malgré l'avertissement, il prend la tête à Karl, choisi à l'étape Nouveau chef.
        Assert.Equal("Le Capitaine reprend la tête de la bande : Karl perd la règle Chef.", vm.LeaderRehireInfoText);
        string[] shown = [nameof(vm.LeaderRecruitmentNoticeText), nameof(vm.HasLeaderRecruitmentNotice), nameof(vm.LeaderRehireInfoText), nameof(vm.HasLeaderRehireInfo)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));
    }

    /// <summary>Retour en arrière, une recrue Chef déjà ajoutée : le chef meurt finalement, et les messages le disent dès que
    /// l'étape se relit.</summary>
    [Fact]
    public void LeaderMessages_ReadAgainWithTheTreasury()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true });
        _roster.SurvivingLeader = _karl.Warrior;
        var vm = Open();
        RecruitHero(vm, _otherTypes[0]);
        Assert.Equal((false, true), (vm.HasLeaderRecruitmentNotice, vm.HasLeaderRehireInfo));
        var log = new PropertyChangedLog(vm);

        (_roster.SurvivingLeader, _roster.LeaderDeadThisGame) = (null, _karl.Warrior);
        vm.RefreshTreasury();

        string[] shown = [nameof(vm.LeaderRecruitmentNoticeText), nameof(vm.HasLeaderRecruitmentNotice), nameof(vm.LeaderRehireInfoText), nameof(vm.HasLeaderRehireInfo)];
        Assert.All(shown, name => Assert.True(log.Raised(name), name));
        Assert.Equal((true, false), (vm.HasLeaderRecruitmentNotice, vm.HasLeaderRehireInfo));
        Assert.Equal("Le livre permet de racheter un Vampire seulement après la prochaine partie.", vm.LeaderRecruitmentNoticeText);
    }

    /// <summary>La partie d'après : le chef racheté reprend la tête à son successeur, simple information.</summary>
    [Fact]
    public void RehiredLeader_ReplacesTheActingOne()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true });
        _roster.SurvivingLeader = _karl.Warrior;
        var vm = Open();
        vm.BuildLeaderCandidates();
        Assert.Equal("Un Vampire pourra être racheté après la prochaine partie : il reprendra alors la tête de la bande.", vm.LeaderNoHireNote);

        RecruitHero(vm, _otherTypes[0]);

        Assert.True(vm.HasLeaderRehireInfo);
        Assert.Equal("Le Vampire reprend la tête de la bande : Karl perd la règle Chef.", vm.LeaderRehireInfoText);
        Assert.False(vm.HasLeaderRecruitmentNotice);
    }

    /// <summary>Le chef renvoyé n'a plus la tête à céder, et l'étape Nouveau chef s'affiche ; un renvoi annulé la retire.</summary>
    [Fact]
    public void DismissedLeader_NoLongerLeads()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true });
        _karl.Warrior.IsLeader = true;
        _roster.SurvivingLeader = _karl.Warrior;
        var vm = Open();
        RecruitHero(vm, _otherTypes[0]);
        Assert.Equal((false, true), (vm.NeedsLeaderSuccession, vm.HasLeaderRehireInfo));

        _karl.IsDismissed = true;
        Assert.Equal((true, false), (vm.NeedsLeaderSuccession, vm.HasLeaderRehireInfo));

        _karl.IsDismissed = false;
        Assert.Equal((false, true), (vm.NeedsLeaderSuccession, vm.HasLeaderRehireInfo));
    }

    /// <summary>Chef renvoyé puis racheté : c'est au successeur choisi qu'il reprend la tête, et le message suit ce choix.</summary>
    [Fact]
    public void RehiredLeader_ReplacesTheChosenSuccessor()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true });
        _gunther.Warrior.Name = "Vlad";
        _rows.Insert(0, _gunther);
        AddHero(4, "Ilse", leadership: 6);
        _karl.Warrior.Leadership = 7;
        _roster.SurvivingLeader = _gunther.Warrior;
        var vm = Open();
        _gunther.IsDismissed = true;
        vm.BuildLeaderCandidates();
        RecruitHero(vm, _otherTypes[0]);
        Assert.Equal("Le Vampire reprend la tête de la bande : Karl perd la règle Chef.", vm.LeaderRehireInfoText);
        var log = new PropertyChangedLog(vm);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Ilse"));

        Assert.Equal("Le Vampire reprend la tête de la bande : Ilse perd la règle Chef.", vm.LeaderRehireInfoText);
        Assert.True(log.Raised(nameof(vm.LeaderRehireInfoText)));
    }

    // --- Terminer ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Succession_SavedWithItsSentence(bool learnsMagic)
    {
        _warbandArchetype.SuccessorLearnsMagic = learnsMagic;
        _warbandArchetype.MagicSchools = [new MagicSchool { Id = 1, Name = "Prières de Sigmar" }];
        var vm = OpenWithDeadLeader();

        var context = await SaveAsync(vm, SaveStepName.LeaderSuccession);

        var call = _leaderCalls.CallsTo(nameof(ILeaderSuccessionService.ApplySuccessionAsync)).Single();
        Assert.Equal([_gunther.Warrior], (IEnumerable<Warrior>)call[0]!);
        Assert.Equal([_karl.Warrior, learnsMagic, !learnsMagic], call[1..]);
        Assert.Equal(["Karl prend la tête de la bande."], context.Sentences);
    }

    /// <summary>Le chef a survécu, ou le promu désigné n'a pas été créé : rien à écrire.</summary>
    [Fact]
    public async Task Succession_WithoutObject_NotSaved()
    {
        _roster.PromotedHeroRows.Add(Row(new Warrior { Name = "Hans", IsHero = true, Leadership = 9 }));
        var vm = OpenWithDeadLeader();
        Assert.Equal("Hans", Selected(vm));
        Assert.Empty((await SaveAsync(vm, SaveStepName.LeaderSuccession)).Sentences);

        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Karl"));
        ReviveLeader();

        Assert.Empty((await SaveAsync(vm, SaveStepName.LeaderSuccession)).Sentences);
        Assert.Empty(_leaderCalls.Calls);
    }

    /// <summary>Le Vampire racheté, relu en base, reprend la tête à Karl.</summary>
    [Fact]
    public async Task RehiredLeader_TakesCommandBack()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", Cost = 110, IsHero = true, IsLeader = true, CanBeRehiredAfterDeath = true });
        var acting = new Warrior { Id = 1, Name = "Karl", IsHero = true, IsLeader = true, WarriorArchetypeId = Champion.Id };
        var vampire = new Warrior { Id = 12, Name = "Vlad", IsHero = true, IsLeader = true, WarriorArchetypeId = 30 };
        _warbandCalls.Returns(nameof(IWarbandService.GetWarriorsAsync), new List<Warrior> { acting, _spearmen.Warrior, vampire });
        var vm = Open();
        Assert.Empty((await SaveAsync(vm, SaveStepName.RehiredLeader)).Sentences);
        Assert.Empty(_warbandCalls.Calls);
        RecruitHero(vm, _otherTypes[0]);

        var context = await SaveAsync(vm, SaveStepName.RehiredLeader);

        Assert.Equal([7, "fr"], _warbandCalls.CallsTo(nameof(IWarbandService.GetWarriorsAsync)).Single());
        var call = _leaderCalls.CallsTo(nameof(ILeaderSuccessionService.ApplyRehiredLeaderAsync)).Single();
        Assert.Equal([acting, vampire], (IEnumerable<Warrior>)call[0]!);
        Assert.Same(vampire, call[1]);
        Assert.Equal(["Vlad prend la tête de la bande."], context.Sentences);
    }

    /// <summary>Un chef recruté dans une bande qui n'en a pas d'autre : personne à remplacer.</summary>
    [Fact]
    public async Task RecruitedLeader_AloneInCommand_NoSentence()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 30, Name = "Vampire", IsHero = true, IsLeader = true });
        _warbandCalls.Returns(nameof(IWarbandService.GetWarriorsAsync),
            new List<Warrior> { new() { Id = 12, Name = "Vlad", IsHero = true, IsLeader = true, WarriorArchetypeId = 30 } });
        var vm = Open();
        RecruitHero(vm, _otherTypes[0]);

        Assert.Empty((await SaveAsync(vm, SaveStepName.RehiredLeader)).Sentences);
        Assert.Empty(_leaderCalls.Calls);
    }

    [Fact]
    public async Task Archive_SavedWithItsSentence()
    {
        _karl.IsKilledInDuel = true;
        var vm = OpenWithDeadLeader();
        Assert.Empty((await SaveAsync(vm, SaveStepName.ArchiveWarband)).Sentences);
        vm.ToggleArchiveWarbandCommand.Execute(null);

        var context = await SaveAsync(vm, SaveStepName.ArchiveWarband);

        var call = _leaderCalls.CallsTo(nameof(ILeaderSuccessionService.ArchiveAsync)).Single();
        Assert.Same(_warband, call[0]);
        Assert.Equal(DateTime.Now, (DateTime)call[1]!, TimeSpan.FromMinutes(1));
        Assert.Equal(["La bande est archivée."], context.Sentences);
    }

    /// <summary>Un Héros désigné et la bande archivée quand même : l'écriture du chef ne fait pas oublier l'archivage annoncé.</summary>
    [Fact]
    public async Task Archive_KeptWithAChosenLeader()
    {
        _otherTypes.Add(new WarriorArchetype { Id = 31, Name = "Nécromancien", IsHero = true, IsDesignatedSuccessor = true });
        var vm = OpenWithDeadLeader();
        vm.SelectLeaderCandidateCommand.Execute(CandidateOf(vm, "Karl"));
        vm.ToggleArchiveWarbandCommand.Execute(null);
        var context = new SaveContext { Language = "fr", FinalDraft = _session.Draft(DraftStage.Final), Recruitment = vm.CurrentDecisions() };

        // Comme l'écriture de la succession.
        _karl.Warrior.IsLeader = true;
        _roster.SurvivingLeader = _karl.Warrior;
        await vm.SaveSteps.Single(s => s.Name == SaveStepName.ArchiveWarband).RunAsync(context);

        Assert.Equal(["La bande est archivée."], context.Sentences);
    }

    /// <summary>Un successeur est réapparu : le bouton d'archivage n'est plus là pour annuler le choix.</summary>
    [Fact]
    public void Archive_IgnoredWhenASuccessorIsBack()
    {
        _karl.IsKilledInDuel = true;
        var vm = OpenWithDeadLeader();
        vm.ToggleArchiveWarbandCommand.Execute(null);

        _karl.IsKilledInDuel = false;
        vm.BuildLeaderCandidates();

        Assert.Equal((false, false, "Karl"), (vm.HasLeaderCollapse, vm.ArchivesWarband, Selected(vm)));
    }

    [Fact]
    public async Task Archive_IgnoredWhenALeaderIsBack()
    {
        _karl.IsKilledInDuel = true;
        var vm = OpenWithDeadLeader();
        vm.ToggleArchiveWarbandCommand.Execute(null);

        ReviveLeader();

        Assert.False(vm.ArchivesWarband);
        Assert.Empty((await SaveAsync(vm, SaveStepName.ArchiveWarband)).Sentences);
        Assert.Empty(_leaderCalls.Calls);
    }
}
