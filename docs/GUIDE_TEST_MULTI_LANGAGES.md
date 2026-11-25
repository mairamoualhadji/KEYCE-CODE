# Guide de Test d'Exécution Multi-Langages dans KEYCE CODE

Ce guide explique étape par étape comment exécuter, compiler et vérifier le bon fonctionnement de tous les langages supportés dans **KEYCE CODE** (**C, C++, Python, JavaScript, Java, Go, Rust, PHP, Ruby, Lua**).

---

## 1. Démarrer l'application

Vous pouvez lancer l'application de deux façons :
- **En ligne de commande** :
  ```powershell
  dotnet run --project KeyceCode.csproj
  ```
- **Directement via l'exécutable compilé** :
  ```powershell
  .\bin\Release\net10.0-windows\KeyceCode.exe
  ```

---

## 2. Vérifier les compilateurs et outils détectés

1. Dans l'application, ouvrez le menu **Aide** > **Outils et compilateurs installés…**.
2. Une boîte de dialogue affiche la liste de tous les outils installés sur votre système :
   - `python` (Python 3.x)
   - `gcc` et `g++` (MinGW C/C++)
   - `javac` et `java` (JDK)
   - `go` (Go compiler)
   - `rustc` (Rust compiler)
   - `node` (Node.js)
   - `php` (PHP CLI)
   - `ruby` (Ruby)
   - `lua` (Lua)
   - `dotnet` (.NET SDK)
   - `git`
3. Si un outil est marqué indisponible ou absent, vous pouvez renseigner sa variable d'environnement (ex: `KEYCE_PYTHON_PATH`, `KEYCE_PERL_PATH`) ou l'ajouter au `PATH`.

---

## 3. Ouvrir le dossier des programmes de test

Des programmes de test prêts à l'emploi ont été créés dans le dossier `samples/` :

```text
samples/
├── python/
│   └── test.py
├── c/
│   └── test.c
├── cpp/
│   └── test.cpp
├── javascript/
│   └── test.js
├── java/
│   └── Test.java
├── go/
│   └── test.go
├── rust/
│   └── test.rs
├── php/
│   └── test.php
├── ruby/
│   └── test.rb
└── lua/
    └── test.lua
```

### Pour ouvrir le dossier dans l'éditeur :
1. Cliquez sur le menu **Fichier** > **Ouvrir un dossier…** (ou le raccourci `Ctrl+K, Ctrl+O`, ou le bouton **Ouvrir un dossier** dans l'Explorateur à gauche).
2. Sélectionnez le dossier `samples` (ou la racine du projet).
3. L'arborescence des fichiers s'affiche instantanément dans le panneau latéral **Explorateur**.

---

## 4. Comment exécuter un programme

Pour exécuter n'importe quel fichier de code ouvert :
1. **Ouvrez le fichier** dans l'éditeur (double-cliquez sur `test.py`, `test.c`, etc. dans l'arborescence).
2. Lancez l'exécution avec l'une des 3 méthodes suivantes :
   - Appuyez sur la touche **F5**.
   - Ou cliquez sur le bouton **▶ Exécuter (F5)** dans la barre d'outils supérieure.
   - Ou cliquez sur le menu **Exécuter** > **Lancer le fichier**.
3. **Résultat immédiat** :
   - L'onglet **Sortie** s'ouvre automatiquement dans le panneau inférieur.
   - La commande exacte exécutée s'affiche en en-tête (ex: `> [Python] python "samples\python\test.py"`).
   - Les messages de sortie, calculs et statuts s'affichent en temps réel.
   - La barre d'état affiche le code de retour et la durée d'exécution (ex: `Exécution terminée (code 0) en 0.25 s`).

---

## 5. Comment tester la compilation sans exécuter

Pour les langages compilés (**C, C++, Rust, Go, Java**) :
1. Avec le fichier ouvert (ex: `test.c` ou `test.cpp`), cliquez sur le bouton **🔨 Compiler** dans la barre d'outils (ou menu contextuel / Palette `Ctrl+Maj+P` > *Projet: Compiler*).
2. L'application invoque le compilateur (`gcc`, `g++`, `rustc`, `javac`, etc.) et analyse la sortie :
   - Si le code est valide : compilation réussie avec code retour `0`.
   - Si le code contient des erreurs : elles sont interceptées par le `BuildDiagnosticParser` et affichées avec précision (fichier, ligne, colonne, gravité, message).

---

## 6. Tester l'interactivité (Stdin / Saisie utilisateur)

1. Ouvrez `samples/python/test.py`.
2. Décommentez les lignes de saisie :
   ```python
   reponse = input("Entrez votre nom : ")
   print(f"Bonjour, {reponse} !")
   ```
3. Appuyez sur **F5**.
4. Le prompt s'affiche dans l'onglet **Sortie**.
5. La **barre d'entrée interactive** tout en bas de l'onglet Sortie devient active :
   - Tapez votre texte dans la zone de saisie.
   - Appuyez sur **Entrée** ou cliquez sur **Envoyer**.
   - Le programme reçoit immédiatement la saisie et affiche la réponse !
6. Vous pouvez arrêter un programme infini à tout moment avec le bouton **Arrêter** rouge.

---

## 7. Gérer les profils du workspace (Presets)

1. Allez dans **Exécuter** > **Gérer les profils du workspace…**.
2. Cliquez sur **Appliquer un modèle prédéfini…**.
3. L'application analyse les fichiers du dossier ouvert et suggère le bon profil (ex: profil Python, C GCC, Rust, Go, etc.).
4. Vous pouvez personnaliser les commandes de compilation, d'exécution, les arguments et les variables d'environnement.
