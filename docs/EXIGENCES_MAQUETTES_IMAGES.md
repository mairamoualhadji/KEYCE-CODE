# Spécification et Matrice des Exigences depuis les Maquettes (`images/`)

Ce document formalise les exigences graphiques, ergonomiques et fonctionnelles issues de l'analyse des 15 captures d'écran de référence contenues dans le dossier `images/` pour **KEYCE CODE**.

---

## 1. Inventaire et Correspondance des Captures

| Capture | Vue / Composant de référence | Exigences associées pour KEYCE CODE |
| :--- | :--- | :--- |
| **Screenshot 194828.png** | **Page d'accueil (Welcome View)** | Titre KEYCE CODE, sous-titre officiel, 2 colonnes : colonne gauche (Démarrer + Récents avec liens cliquables), colonne droite (Parcours de prise en main & apprentissage), bouton de connexion GitHub, case à cocher "Afficher au démarrage". |
| **Screenshot 194855.png** | **Éditeur vide (Empty state)** | Logo filigrane centré, aide-mémoire visuel des raccourcis essentiels (`Ctrl+Alt+I` Chat IA, `Ctrl+Shift+P` Commandes, `Ctrl+R` Récents, `Ctrl+O` Fichier, `Ctrl+K, Ctrl+O` Dossier). |
| **Screenshot 194922.png** | **Menu Fichier (File Menu)** | Nouveau fichier, Ouvrir fichier, Ouvrir dossier, Projets récents, Enregistrer, Enregistrer sous, Enregistrer tout, Auto-save, Préférences, Fermer onglet, Quitter. |
| **Screenshot 194950.png** | **Menu Édition (Edit Menu)** | Annuler, Rétablir, Couper, Copier, Coller, Rechercher, Remplacer, Rechercher dans les fichiers, Remplacer dans les fichiers, Commenter/Décommenter la sélection. |
| **Screenshot 195024.png** | **Menu Affichage (View Menu)** | Palette de commandes, Explorateur, Recherche, Contrôle source, Exécuter, Extensions, Chat IA, Sortie, Compilation, Terminal, Retour à la ligne (Word Wrap). |
| **Screenshot 195040.png** | **Menu Exécuter (Run Menu)** | Lancer le fichier, Compiler, Débogage (F5 / Maj+F5), Pas à pas (F10/F11), Points d'arrêt (F9), Profils de workspace. |
| **Screenshot 195121.png** | **Palette Quick Open & Commandes** | Champ de recherche central avec filtres rapides (`>` commandes, `:` ligne, `@` symbole, `%` texte), raccourcis affichés à droite. |
| **Screenshot 195140.png** | **Menu Préférences (Roue crantée ⚙)** | Menu contextuel de la barre d'activité : Palette, Paramètres (`Ctrl+,`), Thèmes (Sombre / Clair), Raccourcis clavier, À propos. |
| **Screenshot 195221.png** | **Menu Compte Utilisateur (👤)** | Statut de connexion GitHub, gestion des comptes et déconnexion. |
| **Screenshot 195236.png** | **Vue Recherche latérale (Search View)** | Entrée de recherche avec options (Casse `Aa`, Mot entier `ab`, Regex `.*`), champ Remplacer, arborescence des résultats. |
| **Screenshot 195247.png** | **Vue Contrôle de Source Git** | Liste des fichiers modifiés/indexés, message de commit, boutons Indexer/Désindexer, Pull, Push, Branch, Stash. |
| **Screenshot 195311.png** | **Vue Extensions (Sidebar)** | Recherche d'extensions, liste des extensions installées avec état Actif/Inactif, version, description et actions. |
| **Screenshot 195328.png** | **Historique Git & Graphe** | Historique des commits, visualisation des branches et des modifications. |
| **Screenshot 195437.png** | **Workbench Complet Actif** | Disposition complète en 5 zones : Barre d'activité verticale (gauche), Barre latérale repliable (Explorateur avec icônes de type de fichiers), Éditeur avec onglets multiples + indicateur de modification + fil d'Ariane, Panneau inférieur (Sortie, Compilation, Terminal ConPTY, IA), Barre d'état (Ln/Col, Espaces, Encodage, CRLF, Langage, Erreurs). |
| **Screenshot 195554.png** | **Sélecteur de Mode de Langage** | Menu de sélection du langage actif (`Ctrl+K, M` ou clic sur `{ } Langage` dans la barre d'état) avec coloration syntaxique immédiate. |

---

## 2. Palette de Couleurs Officielle KEYCE CODE

- **Arrière-plan principal (Dark)** : `#1e1e1e` / `#202227`
- **Barre d'activité (gauche)** : `#181a1f`
- **Barre latérale (Sidebar)** : `#252830`
- **Barre de titre / Menus** : `#1e1e1e` / `#252830`
- **Panneau inférieur (Sortie / Terminal)** : `#181a1f` / `#1c1f26`
- **Barre d'état (Status Bar)** : `#007acc` (Bleu accentué) ou `#181a1f` avec accents contrastés
- **Boutons d'action primaire** : `#0e639c` (Hover : `#1177bb`)
- **Texte principal** : `#dcdcdc` / `#ffffff`
- **Texte secondaire / Raccourcis** : `#858585` / `#9da5b4`

---

## 3. Matrice de Traçabilité des Tâches Membre 1 (Interface)

- **P0-04** : Transformation de chaque capture en exigences formalisées (ce document).
- **P0-05** : Validation de l'identité visuelle, logo officiel, palette et thèmes clair/sombre.
- **P2-01** : Implémentation du découpage en 5 zones majeures (Activité, Sidebar, Éditeur, Panneau inférieur, Status bar).
- **P2-03** : Redimensionnement interactif (`SplitContainer`), masquage (`Ctrl+B`) et restauration.
- **P2-04** : Logo officiel KEYCE, typographie Segoe UI / Cascadia Code, icônes d'outils et états.
- **P2-05** : Thèmes Sombre / Clair avec respect strict des contrastes WCAG.
- **P2-06** : Adaptation haute résolution (DPI 100%, 125%, 150%) et fenêtres de dialogue redimensionnables sans coupure.
