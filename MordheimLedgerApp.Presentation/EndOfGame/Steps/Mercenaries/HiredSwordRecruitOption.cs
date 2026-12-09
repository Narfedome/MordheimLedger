using MordheimLedgerApp.Core.Models.Library;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;

/// <summary>Une ligne du sélecteur de recrutement d'un Franc-Tireur : « Aucun » (HiredSword null) en premier, puis les
/// Francs-Tireurs recrutables.</summary>
public sealed record HiredSwordRecruitOption(string DisplayName, HiredSword? HiredSword);
