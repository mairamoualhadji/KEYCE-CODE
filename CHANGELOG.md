# Changelog — KEYCE CODE

## [1.0.0] — 2026-11-29

### Ajouts principaux
- **Interface & Workbench (`P2`)** : page d'accueil (`WelcomeView`), état vide (`EmptyEditorView`), barre d'activité, onglets éditeur style VS Code, thème clair/sombre, sélecteur de langage cliquable, compteurs erreurs/avertissements, palette de commandes (`>`, `@`, `:`, `%`), menu engrenage Préférences, boîtes de dialogue redimensionnables.
- **Éditeur & Diagnostics (`P3`–`P5`)** : AvalonEdit, coloration multi-langages, recherche/remplacement regex, symboles, définition, références, renommage, formatage, diagnostics Roslyn en direct avec survol (hover) et navigation précise.
- **Multi-langages & Exécution (`P6`)** : C#, Python, C/C++, JavaScript/TypeScript, PHP, Java, Go, Rust, HTML/CSS/Markdown preview, profils et tâches workspace.
- **Terminal & Tâches (`P7`)** : ConPTY + redirection standard, profils `cmd` et `PowerShell`, couleurs ANSI, Ctrl+C et programmes interactifs, tâches workspace.
- **Git & GitHub (`P8`)** : statut, diff, stage, unstage, commit intégré, branches, historique, résolution de conflits, connexion GitHub facultative via Git Credential Manager et révocation sécurisée (`WindowsCredentialStore`).
- **Débogage & Tests (`P9`)** : client DAP (`vsdbg.exe`), points d'arrêt, pas à pas (`F10`, `F11`, `Maj+F11`), pile et variables, runner `dotnet test`.
- **Extensions & IA (`P10`–`P11`)** : extensions isolées, routeur multi-fournisseurs (Gemini 1/2, Groq 1/2, Ollama local), secrets protégés par Windows Credential Manager, agent IA avec aperçu diff et restauration.
- **Pédagogie & Mode Examen (`P12`)** : indices pédagogiques (`LearningHintService`), politique d'examen configurable (`ExamPolicyService`), blocage vérifié IA/Extensions/Terminal/Presse-papiers et journal d'audit `exam-audit.log`.

### Publication Windows & Procédure de retour arrière
- **Commande de publication** :
  ```powershell
  dotnet publish KeyceCode.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64
  ```
- **Retour arrière (rollback)** : conserver le dossier `publish/` précédent ou revenir au tag Git `v1.0.0` (`git checkout <tag-precedent>`), puis relancer `dotnet build -c Release` et `dotnet test`.
