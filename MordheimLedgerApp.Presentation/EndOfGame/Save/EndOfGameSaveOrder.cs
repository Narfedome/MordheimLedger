namespace MordheimLedgerApp.Presentation.EndOfGame.Save;

/// <summary>Ordre des écritures de la Fin de partie à Terminer : celui de la déclaration de <see cref="SaveStepName"/>,
/// seule source de cet ordre. Des contraintes en dépendent : la maladie passe après les issues des guerriers (qui
/// resynchronisent leur statut), les délais des Dramatis Personae sont levés avant les départs (qui en posent de
/// nouveaux), les renvois après les morts de la partie.</summary>
public static class EndOfGameSaveOrder
{
    public static readonly IReadOnlyList<SaveStepName> Names = Enum.GetValues<SaveStepName>();
}
