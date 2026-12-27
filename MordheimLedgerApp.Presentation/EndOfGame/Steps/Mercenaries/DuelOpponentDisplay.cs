using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.Components;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Mercenaries;

/// <summary>Un profil de duel (nom/stats/compétences via Persona, équipement déjà résolu à part). Type de haut niveau
/// plutôt qu'imbriqué dans le ViewModel, pour rester référençable depuis x:DataType en XAML sans la syntaxe de type
/// imbriqué (peu fiable côté compilateur XAML source-gen de ce projet).</summary>
public sealed record DuelOpponentDisplay(DramatisPersona Persona, List<EquipmentQuantityChip> Equipment);
