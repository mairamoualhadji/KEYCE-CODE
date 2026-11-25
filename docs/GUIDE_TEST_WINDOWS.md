# KEYCE CODE — Guide de test Windows reproductible

Ce document décrit les vérifications à faire après un clone ou un `pull`. Il
complète `STRATEGIE_TEST.md` et sert de preuve pour les lots du fichier Excel.

## 1. Préparer un terminal propre

Utiliser PowerShell 5.1, PowerShell 7 ou Git Bash. Ouvrir un nouveau terminal
après toute installation afin que le `PATH` soit relu.

```powershell
Set-Location "C:\Users\USER\Documents\keyce\Bachelor2_2026-2027\Semestre 1\programmation\TP\Keyce_code\KEYCE-CODE"
git status --short --branch
dotnet --version
git --version
```

Le projet cible `net10.0-windows`. Le SDK .NET 10 doit donc être présent. Les
autres langages sont optionnels : KEYCE CODE les détecte et explique lorsqu'un
interpréteur manque.

Vérifications optionnelles :

```powershell
python --version
node --version
php -v
java --version
go version
rustc --version
g++ --version
```

Une commande absente n'empêche pas l'éditeur de démarrer ; elle empêche
seulement l'exécution du langage concerné.

## 2. Vérification automatisée obligatoire

Exécuter les commandes séparément pour éviter qu'un texte de diagnostic soit
interprété comme un argument MSBuild :

```powershell
dotnet restore
dotnet build -c Release -p:UseSharedCompilation=false
dotnet test KeyceCode.Tests\KeyceCode.Tests.csproj -c Release --no-restore -p:UseSharedCompilation=false
git diff --check
```

Résultat attendu : restauration réussie, build sans erreur, tous les tests
réussis et aucune sortie de `git diff --check`. Le dossier
`bin\Release\net10.0-windows` est généré localement par le build ; il n'est pas
nécessaire de le copier dans Git pour que les autres membres reconstruisent la
même application.

Pour démarrer l'application depuis les sources :

```powershell
dotnet run --project KeyceCode.csproj
```

## 3. Recette manuelle de l'éditeur

1. Créer deux fichiers de langages différents et vérifier les onglets,
   l'onglet actif, le marqueur de modification et `Ctrl+S`.
2. Vérifier `Ctrl+Z`, `Ctrl+Y`, indentation, fermeture automatique des
   parenthèses/accolades/guillemets et `Ctrl+Espace`.
3. Vérifier la coloration dans `.cs`, `.py`, `.js`, `.ts`, `.jsx`, `.tsx`,
   `.php`, `.java`, `.go`, `.rs`, `.sql`, `.html`, `.css`, `.scss`, `.less`,
   `.md`, `.ps1`, `.psm1`, `.bat` et `.sh`.
4. Introduire une erreur C# volontaire. Vérifier le soulignement ondulé rouge,
   le numéro de ligne/colonne, la gouttière et le clic depuis Problems.
5. Tester rechercher/remplacer, aller à la ligne, symboles et formatage.
6. Fermer un onglet modifié avec sa croix, `Ctrl+W` et le clic milieu : une
   confirmation doit apparaître. Tester aussi « fermer tous les onglets ».
7. Redémarrer KEYCE CODE et vérifier la restauration de session.

## 4. Recette terminal et exécution

Dans le terminal intégré, vérifier qu'une commande reste interactive :

```text
cmd /c "set /p value=Valeur: & echo Recu:%value%"
```

Saisir une valeur puis vérifier la sortie. Tester ensuite une commande longue,
son arrêt, une commande inexistante et `Ctrl+C`. Les lignes peuvent être
sélectionnées avec `Ctrl`/`Shift` et copiées avec `Ctrl+C`.

Pour chaque langage installé, exécuter un programme minimal qui affiche un
résultat et un programme qui retourne une erreur. Vérifier le code de sortie,
la console et le panneau d'erreurs. Pour C# : ouvrir un `.csproj`, compiler,
exécuter, puis lancer un test depuis le profil correspondant.

Le backend terminal sûr par défaut est le shell redirigé. Le backend ConPTY
reste expérimental et désactivé par défaut ; ne pas définir
`KEYCE_ENABLE_CONPTY=1` pendant la recette normale.

## 5. Recette Git et GitHub facultatif

Sans compte GitHub, ouvrir un dépôt local, modifier un fichier et vérifier
status, diff, stage, commit local, branche et historique. Les opérations
locales doivent fonctionner sans connexion.

Pour GitHub, utiliser le bouton de connexion du profil. L'authentification est
déléguée à Git Credential Manager : KEYCE CODE ne demande ni ne stocke le mot
de passe. Vérifier connexion, affichage du compte, déconnexion et changement de
compte. Le dépôt local et ses commits doivent rester intacts.

En cas de conflit, vérifier que les fichiers conflictuels sont signalés,
ouvrir le fichier, puis tester les actions « garder le nôtre », « garder
l'autre » et « marquer résolu ». Après résolution, le conflit ne doit plus
apparaître dans Source Control.

## 6. Recette compilation, diagnostics et débogage

Compiler un projet correct puis un projet contenant une erreur. Vérifier que
les diagnostics sont visibles dans Output/Problems et que le clic amène à la
bonne ligne. Les warnings doivent être jaunes et les erreurs rouges.

Pour le débogage, vérifier d'abord :

```powershell
Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio" -Filter vsdbg.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName
```

Si aucun chemin n'est retourné, installer Visual Studio/Build Tools avec les
composants .NET nécessaires, ou renseigner le chemin complet dans les
paramètres KEYCE CODE / `KEYCE_VSDBG_PATH`. Puis tester lancement, arrêt,
continue, pause, frames, variables locales et redémarrage après sortie du
programme. Un adaptateur absent ou terminé doit produire un message explicite,
pas un gel de l'interface.

## 7. Preuve à reporter dans le fichier Excel

Pour chaque ligne, renseigner uniquement `Terminé` après :

- test automatisé associé réussi ;
- recette manuelle réussie quand elle est demandée ;
- absence de régression sur build Release ;
- preuve courte : commande, résultat, date et éventuelle capture.

Si une dépendance externe manque, conserver `En cours`, inscrire le blocage
dans la colonne preuve et ne pas masquer le problème en désactivant le test.

## 8. État de référence du lot actuel

La dernière régression connue a produit un build Release sans erreur et
`260/260` tests réussis. Le terminal redirigé, les diagnostics, la résolution
de conflits Git et les erreurs DAP sont couverts automatiquement. Les sessions
réelles avec GitHub, `vsdbg.exe` et les interpréteurs installés sur chaque
machine restent des validations manuelles.
