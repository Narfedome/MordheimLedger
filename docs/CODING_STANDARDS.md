# Règles de relecture

Lues par l'agent de relecture, avec le diff. Elles portent sur les jugements qu'aucun outil ne vérifie. Ce qui se vérifie mécaniquement passe par `scripts/check.sh` et la CI. La forme d'un constat (preuve, étiquette Important, Nit ou Préexistant) vient de `/izanagi:milestone` : ce fichier ne contient que les règles du projet.

Ce fichier porte les règles communes à tous les langages. Une règle propre à un langage va dans `docs/standards/<langage>.md`.

## Ce qu'est un bug dans Mordheim Ledger

Cherche d'abord ces défaillances. Ce sont elles qui coûtent cher une fois livrées.

- **Écart à la spec.** Un comportement qui contredit la spec ou le plan du jalon, même si le code est propre.

<!-- Ajoute une ligne par classe de défaillance propre au projet : perte de données, état laissé en vrac, écart entre plateformes… -->

## Tests

- **Comportement réel.** Chaque test affirme un résultat observable. Un test qui ne fait que s'exécuter sans affirmer n'en est pas un.
- **Valeurs attendues en dur.** Une valeur attendue s'écrit en dur, tirée du livre ou calculée à la main. Elle n'est jamais recalculée par le code, la table ou la règle testés : un test qui appelle `WyrdstoneShardsTable.GetShards` pour son attendu passe même quand le barème est faux.
- **Vrai parcours, vrai catalogue.** Chaque écriture de la Fin de partie a un test qui passe par l'assistant et le contenu officiel. Des données de test simplifiées ont caché les batailles manquées et l'artefact jamais ajouté à la réserve.
- **Guerrier disparu en route.** Chaque étape de la Fin de partie est testée avec un guerrier ou un groupe mort, renvoyé ou promu à une autre étape.

## Code

<!-- Les règles de conception que le projet tient : une seule source pour une règle, frontières entre modules, langue des messages… -->

- **Figer avant d'écrire.** Ce dont dépend un enregistrement se lit avant la première écriture. Une propriété recalculée pendant l'enregistrement voit les guerriers déjà modifiés : les blessés du jour décomptaient ainsi la bataille qu'ils venaient de jouer.

## Hors revue

Ne relis pas ces chemins, même s'ils sont dans le diff : `docs/plans/`, `.izanagi/`.
