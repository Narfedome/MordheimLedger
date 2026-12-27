using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Core.Models;

/// <summary>
/// A single warband member (Hero) OR an entire Henchman group (rulebook: "Henchmen groups gain
/// experience collectively and gain advances together" - a group is mechanically one entity, not N
/// individuals). WarriorArchetypeId records which template this row was recruited from (for display
/// and for MaxCount tracking) — the stat fields below are its own copy, seeded from that archetype at
/// recruitment, then advancing via Experience (individually for a Hero, collectively for the whole
/// Henchman group this row represents).
///
/// Exactly one of WarriorArchetypeId/HiredSwordId is ever set: a row recruited from the ordinary
/// Hero/Henchman roster carries WarriorArchetypeId (HiredSwordId null); a row recruited from the
/// separate Hired Sword catalogue (see Library.HiredSword) carries HiredSwordId instead
/// (WarriorArchetypeId null) - see IsHiredSword and EntityMapping.ToWarrior(this HiredSword, ...).
/// </summary>
public class Warrior
{
    public int Id { get; set; }
    public int WarbandId { get; set; }
    public int? WarriorArchetypeId { get; set; }

    /// <summary>Non-null only for a warrior recruited from the Hired Sword catalogue (see
    /// Library.HiredSword) rather than an ordinary WarriorArchetype - see the class doc's invariant.</summary>
    public int? HiredSwordId { get; set; }

    /// <summary>True for a Hired Sword-recruited row. IsHero stays false for these (Henchman D6 Injury
    /// table, Henchman XP-milestone spacing, Henchman-slot roster placement - all correct per the
    /// rulebook), but Advances still roll on the Hero table ("roll on the Heroes Advancement table as
    /// opposed to Henchmen") - every call site that picks HeroAdvanceTable/HenchmanAdvanceTable checks
    /// `IsHero || IsHiredSword` instead of IsHero alone (see WarriorOutcomeRow.SyncAdvanceRolls/
    /// SyncExplorationAdvanceRolls, AdvanceStepsViewModel) - the one place these two
    /// concerns needed decoupling.</summary>
    public bool IsHiredSword => HiredSwordId.HasValue;

    /// <summary>Snapshot of HiredSword.BaseRating at recruitment (see EntityMapping.ToWarrior(this
    /// HiredSword, ...)) - null for an ordinary Hero/Henchman, whose Rating contribution is derived from
    /// IsLargeCreature instead (see Core.Rules.WarbandRatingRules.WarriorContribution). Never a live
    /// re-lookup against the catalogue - same "snapshot at recruit time, never retroactive" convention
    /// as every other stat on this class.</summary>
    public int? HiredSwordBaseRating { get; set; }

    /// <summary>True right after "Returning a Favour" (Exploration 3,6) grants this Hired Sword for free
    /// - his very next upkeep charge (End of Game's "Francs-Tireurs" step) is skipped and this flag is
    /// cleared, then he behaves exactly like a normally-recruited Hired Sword from then on. False for
    /// every other warrior.</summary>
    public bool HiredSwordUpkeepPrepaid { get; set; }

    /// <summary>Non-null only for a warrior recruited from the Dramatis Personae catalogue (see
    /// Library.DramatisPersona) - a third parallel to HiredSwordId, but NOT the same shape: unlike a
    /// Hired Sword, EntityMapping.ToWarrior(this DramatisPersona, ...) sets IsHero TRUE and
    /// GainsExperience FALSE, straight from the rulebook's own "Experience, Injuries and Equipment"
    /// section for special characters ("do not earn Experience points... suffer serious injuries, just
    /// like Heroes"). That gets the full Hero-shaped post-battle Serious Injury flow (D66 table,
    /// Captured/Sold to the Pits...) for free via the plain Warrior.IsHero checks already spread through
    /// WarriorOutcomeRow, without needing to also recognize IsDramatisPersona at each one. Roster
    /// grouping still keeps them in their own block, not Heroes (see WarbandDetailViewModel.LoadAsync).
    /// Still deliberately NOT wiring every OTHER HiredSword integration point (Wyrdstone-sale headcount
    /// exclusion, a dedicated upkeep step, Wanderer one-battle lifecycle...) - those stay manual/
    /// player-tracked until a real need surfaces, same incremental precedent as HiredSword's own
    /// history.</summary>
    public int? DramatisPersonaId { get; set; }

    public bool IsDramatisPersona => DramatisPersonaId.HasValue;

    /// <summary>Snapshot of DramatisPersona.RatingBonus at recruitment - same "never a live re-lookup"
    /// convention as HiredSwordBaseRating.</summary>
    public int? DramatisPersonaRatingBonus { get; set; }

    /// <summary>Only meaningful for Ulli &amp; Marquand's "A Fistful of Crowns" bribe rule (2026-09-01) -
    /// manually toggled by the player on the roster card once an enemy successfully bribes the pair away
    /// mid-battle (the app can't detect this itself, see the SpecialRule's own description). While true,
    /// this warrior's Rating contribution is excluded from WarbandDetailViewModel's Rating sum (they're
    /// fighting for someone else this battle) but the row stays fully in the roster - not deleted, not
    /// moved. Moot beyond that single battle since Ulli &amp; Marquand are Wanderers and leave
    /// the roster at every End of Game
    /// (IsWanderer) whether or not they were hostile this battle. False for every other warrior.</summary>
    public bool IsHostileThisBattle { get; set; }

    /// <summary>Ennemis mis hors de combat par ce Héros pendant la partie en cours, comptés sur la fiche et proposés en XP à la
    /// Fin de partie. Remis à zéro au début de chaque partie (WarbandService.ResetEnemiesOutOfActionAsync) : hors partie, la
    /// valeur gardée ne veut rien dire, passer par Rules.EnemiesOutOfActionRules.</summary>
    public int EnemiesOutOfAction { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Photo of the player's own miniature (a Hero, or the whole Henchman group) - a path
    /// RELATIVE to the app data directory (see Services.WarriorPhotoStore), never the image itself: the
    /// file lives on disk next to the database, not in it. Null = no photo. Deleted along with the
    /// warrior (WarbandService.DeleteWarriorAsync) and not carried over by CloneAsPromotedHero (the
    /// promoted Hero is a different miniature from the group it leaves).</summary>
    public string? PhotoPath { get; set; }

    public bool IsHero { get; set; }
    public int Cost { get; set; }
    public int Experience { get; set; }
    public WarriorStatus Status { get; set; } = WarriorStatus.Active;

    /// <summary>Only meaningful while Status is Sick - how many MORE End of Game runs this warrior
    /// stays Sick, decremented (not unconditionally cleared) each time - see
    /// PostBattleSequenceService.ApplySicknessAsync. 1 for every source that meant
    /// "misses exactly the next game" (the Exploration chart's Puits failure, a light Arm Wound/
    /// Smashed Leg), a D3 roll for Deep Wound (Core.Rules.SeriousInjuryEffectTable.
    /// SeriousInjuryEffectKind.MissGamesRollD3) - the only source needing more than 1. Left at its
    /// stale value once Status returns to Active; not read unless Status is Sick.</summary>
    public int SickGamesRemaining { get; set; }

    /// <summary>Always 1 for a Hero (meaningless otherwise). For a Henchman group, how many living
    /// models remain in it - the whole point of the group being one row instead of N: casualties just
    /// decrement this (down to deletion at 0), while XP/equipment/skills stay shared across whoever's
    /// left, matching the rulebook rather than the historical "Status.Dead per individual" model.</summary>
    public int HeadCount { get; set; } = 1;

    public int Movement { get; set; }

    /// <summary>Non-null overrides the displayed Movement value with free text (e.g. "2D6" for Cave
    /// Squigs, whose Movement isn't a fixed characteristic) - copied from the recruiting
    /// WarriorArchetype, see WarriorArchetype.MovementOverride/MovementDisplay.</summary>
    public string? MovementOverride { get; set; }

    /// <summary>What the UI should actually show for Movement - MovementOverride if set, otherwise the
    /// plain numeric Movement.</summary>
    public string MovementDisplay => MovementOverride ?? Movement.ToString();

    public int WeaponSkill { get; set; }
    public int BallisticSkill { get; set; }
    public int Strength { get; set; }
    public int Toughness { get; set; }
    public int Wounds { get; set; }
    public int Initiative { get; set; }
    public int Attacks { get; set; }
    public int Leadership { get; set; }

    /// <summary>Snapshot of the stat line above at the moment THIS row started existing - recruitment
    /// (EntityMapping.ToWarrior) or, for a Henchman promoted to Hero, the moment of promotion
    /// (CloneAsPromotedHero, which resets the baseline to whatever the group had earned by then rather
    /// than the Henchman archetype's original template). Never touched again afterwards - purely a
    /// reference point for the IncreasedSinceStart/DecreasedSinceStart computed properties below, which
    /// StatRowView's DataTriggers use to color a stat that has moved since (WarbandDetailPage) - same
    /// snapshot-at-creation-time convention as MaxMovement/etc. below.</summary>
    public int StartingMovement { get; set; }
    public int StartingWeaponSkill { get; set; }
    public int StartingBallisticSkill { get; set; }
    public int StartingStrength { get; set; }
    public int StartingToughness { get; set; }
    public int StartingWounds { get; set; }
    public int StartingInitiative { get; set; }
    public int StartingAttacks { get; set; }
    public int StartingLeadership { get; set; }

    /// <summary>Movement excluded (MovementIncreased/MovementDecreased below instead) - MovementOverride
    /// (e.g. Cave Squigs' "2D6") means the numeric Movement isn't even what's displayed
    /// (MovementDisplay), so a plain int comparison would be meaningless whenever it's set.</summary>
    public bool MovementIncreased => MovementOverride is null && Movement > StartingMovement;
    public bool MovementDecreased => MovementOverride is null && Movement < StartingMovement;
    public bool WeaponSkillIncreased => WeaponSkill > StartingWeaponSkill;
    public bool WeaponSkillDecreased => WeaponSkill < StartingWeaponSkill;
    public bool BallisticSkillIncreased => BallisticSkill > StartingBallisticSkill;
    public bool BallisticSkillDecreased => BallisticSkill < StartingBallisticSkill;
    public bool StrengthIncreased => Strength > StartingStrength;
    public bool StrengthDecreased => Strength < StartingStrength;
    public bool ToughnessIncreased => Toughness > StartingToughness;
    public bool ToughnessDecreased => Toughness < StartingToughness;
    public bool WoundsIncreased => Wounds > StartingWounds;
    public bool WoundsDecreased => Wounds < StartingWounds;
    public bool InitiativeIncreased => Initiative > StartingInitiative;
    public bool InitiativeDecreased => Initiative < StartingInitiative;
    public bool AttacksIncreased => Attacks > StartingAttacks;
    public bool AttacksDecreased => Attacks < StartingAttacks;
    public bool LeadershipIncreased => Leadership > StartingLeadership;
    public bool LeadershipDecreased => Leadership < StartingLeadership;

    /// <summary>Which EquipmentList this warrior may buy starting equipment from - copied from the
    /// recruiting WarriorArchetype at recruitment (see WarriorArchetype.EquipmentListId), null = no
    /// equipment usable. Editing the archetype's list later doesn't retroactively change this.</summary>
    public int? EquipmentListId { get; set; }

    /// <summary>Copied from the recruiting WarriorArchetype - see WarriorArchetype.CanUseEquipment.
    /// False hides the "+" equipment button entirely for this warrior/Henchman group.</summary>
    public bool CanUseEquipment { get; set; } = true;

    /// <summary>Which of the 6 rulebook Skill lists this warrior may pick an Advance from - copied from
    /// the recruiting WarriorArchetype at recruitment (see WarriorArchetype.AllowedSkillCategories), so
    /// the End of Game Advance skill picker can filter to it (see AdvanceStepsViewModel.
    /// PickAdvanceSkill). Empty = not seeded/unknown, not "may pick nothing".</summary>
    public List<Library.SkillCategory> AllowedSkillCategories { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/EquipmentItem join table — not persisted on this object.</summary>
    public List<WarriorEquipment> Equipment { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/Skill join table — not persisted on this object.</summary>
    public List<WarriorSkill> Skills { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/Injury join table — not persisted on this object. Both
    /// the End of Game Serious Injury roll and manual additions (WarriorEditDialog) go through this
    /// same list — see InjuryService.ResolveInjuryAsync.</summary>
    public List<WarriorInjury> Injuries { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/WarriorHatred join table - not persisted on this
    /// object. Fed only by the End of Game "Rancune" Serious Injury result (see
    /// InjuryService.AddHatredAsync), no manual-add UI - unlike Injuries, there's no free-standing
    /// catalog to pick from.</summary>
    public List<WarriorHatred> Hatreds { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/Spell join table — not persisted on this object. Which
    /// specific spells this warrior has learned from its band's granted magic school(s) (a caster
    /// doesn't know the whole table at once, see WarriorSpell) — empty for non-casters.</summary>
    public List<WarriorSpell> Spells { get; set; } = new();

    /// <summary>Loaded separately via the Warrior/Mutation join table — not persisted on this object.
    /// Only meaningful for warriors whose archetype has CanBuyMutations set — empty otherwise.</summary>
    public List<WarriorMutation> Mutations { get; set; } = new();

    /// <summary>Null = no animal assigned. An EquipmentItem with Category == Animal, resolved separately
    /// by WarbandService (not a join table - a warrior can only have one animal at a time, picking a new
    /// one replaces this).</summary>
    public Library.EquipmentItem? Animal { get; set; }

    /// <summary>Copied from the recruiting WarriorArchetype - see WarriorArchetype.IsLargeCreature.</summary>
    public bool IsLargeCreature { get; set; }

    /// <summary>Copied from the recruiting WarriorArchetype - see WarriorArchetype.GainsExperience. Used
    /// by the End of Game wizard to exclude this warrior from the Experience/Advance steps entirely.</summary>
    public bool GainsExperience { get; set; } = true;

    /// <summary>True for the one warrior recruited from a warband's sole mandatory "no more, no less"
    /// leader-type archetype (WarriorArchetype.MinCount.HasValue, e.g. the Captain/Vampire/Orc Boss -
    /// every warband has exactly one) - copied at recruitment, same idiom as IsHero/GainsExperience.
    /// Identifies "the warband leader" for rulebook rules that target them specifically (e.g. Shattered
    /// Building's Leadership test - Bâtiment Éventré), rather than any Hero the player picks. False for
    /// every other warrior, including every other Hero.</summary>
    public bool IsLeader { get; set; }

    /// <summary>Lance les sorts/prières de la bande parce qu'il a succédé au chef d'une bande « Le successeur apprend la
    /// magie » (WarbandArchetype.SuccessorLearnsMagic) - en plus de WarriorArchetype.IsSpellcaster, jamais à sa place.</summary>
    public bool CastsAsSuccessor { get; set; }

    /// <summary>À sa première progression après la succession, il peut choisir un sort/une prière au lieu de lancer
    /// les dés (errata p. 117) ; remis à faux une fois cette progression faite.</summary>
    public bool HasPendingSuccessorSpell { get; set; }

    /// <summary>Dépendant (Ombre Cramoisie : 2-3 au jet d'après-bataille) : objet dont il lui faut une dose avant chaque
    /// bataille, sinon il quitte la bande - rappelé au début de partie, retirable par « Corriger la fiche ».</summary>
    public int? AddictedToEquipmentItemId { get; set; }

    /// <summary>Règles spéciales gagnées en cours de campagne hors type (Champignons bonnets de fou : Stupidité permanente).</summary>
    public List<int> GainedSpecialRuleIds { get; set; } = new();

    /// <summary>Cause de sortie d'un guerrier Mort ou Retraité (Mentions honorables) - voir Core.Rules.HonorableMentionRules.</summary>
    public OutOfPlayReason OutReason { get; set; }

    /// <summary>Rappel de l'équipement qu'il portait en partant (noms séparés par des virgules) : l'équipement réel a quitté
    /// la bande avec lui, la carte des Mentions honorables n'en garde que le souvenir.</summary>
    public string? EquipmentAtDeparture { get; set; }

    /// <summary>École de magie apprise en propre (Grimoire + Savoir Arcanique : la Magie Mineure), en plus des écoles de
    /// la bande - fait du guerrier un lanceur de sorts. Voir Core.Rules.TomeOfMagicRules.</summary>
    public int? ExtraMagicSchoolId { get; set; }

    /// <summary>Racial characteristic maximums, snapshotted from the recruiting WarriorArchetype's
    /// RacialProfile at recruitment (see EntityMapping.ToWarrior) - same snapshot-at-recruit-time
    /// convention as the rest of the stat line, not a live reference: editing the RacialProfile catalog
    /// later doesn't retroactively change an already-recruited Warrior's own maximums. Consumed by
    /// Core.Rules.CharacteristicIncreaseRules when resolving an Advance result. All 9 nullable: null
    /// means no known ceiling - either this archetype's RacialProfile isn't resolved (RacialProfiles.json
    /// deliberately only covers creature types with confirmed official numbers, or the archetype never
    /// gains Experience at all) or, for MaxMovement specifically, a free-text override race (e.g. Cave
    /// Squigs' "2D6"). Never blocks Progression by itself - see CharacteristicMaxes' doc.</summary>
    public int? MaxMovement { get; set; }
    public int? MaxWeaponSkill { get; set; }
    public int? MaxBallisticSkill { get; set; }
    public int? MaxStrength { get; set; }
    public int? MaxToughness { get; set; }
    public int? MaxWounds { get; set; }
    public int? MaxInitiative { get; set; }
    public int? MaxAttacks { get; set; }
    public int? MaxLeadership { get; set; }

    /// <summary>Henchman-only "never twice" tracking (rulebook: a Henchman group may only ever add +1 to
    /// any single characteristic) - see Core.Rules.CharacteristicField/CharacteristicIncreaseRules.
    /// IsEligibleForHenchmanIncrease. Meaningless for a Hero (always empty), who has no such
    /// restriction.</summary>
    public List<CharacteristicField> IncreasedCharacteristics { get; set; } = new();
}
