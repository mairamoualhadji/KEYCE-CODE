using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms.Integration;
using KeyceCode.Models;
using KeyceCode.Services;
using KeyceCode.ViewModels;
using KeyceCode.Views;

namespace KeyceCode;

public sealed class Form1 : Form
{
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill, Appearance = TabAppearance.Normal, DrawMode = TabDrawMode.OwnerDrawFixed };
    private readonly ExplorerView explorer = new(new ProjectViewModel(new FileService(), new ProjectService()));
    private readonly SourceControlView sourceControl = new();
    private readonly SearchView searchView = new();
    private readonly FileService fileService = new();
    private readonly SettingsService settingsService = new();
    private readonly System.Windows.Forms.Timer autoSaveTimer = new();
    private readonly ISecretStore secretStore = new FallbackSecretStore(new WindowsCredentialStore(), new DpapiSecretStore());
    private AiRouterService aiRouter = new([]);
    private AppSettings settings = new();
    private readonly CodeAnalysisService codeAnalysisService = new();
    private readonly LearningHintService learningHintService = new();
    private readonly FormatService formatService = new();
    private readonly DocumentPersistenceService documentPersistenceService;
    private readonly CodeSymbolService codeSymbolService = new();
    private readonly CodeRenameService codeRenameService = new();
    private readonly CodeReferenceService codeReferenceService = new();
    private readonly SearchService searchService = new();
    private readonly TextSearchService textSearchService = new();
    private readonly AiAgentService aiAgentService;
    private readonly LanguageRunnerService languageRunnerService = new();
    private readonly ToolRegistryService toolRegistryService = new();
    private readonly WorkspaceProfileService workspaceProfileService = new();
    private readonly WorkspaceTaskService workspaceTaskService = new();
    private readonly PreviewService previewService = new();
    private readonly ScriptRunnerService scriptRunnerService = new();
    private readonly TestService testService = new();
    private readonly DebuggerService debuggerService = new();
    private readonly ExtensionService extensionService = new();
    private readonly CommandRegistryService commandRegistry = new();
    private readonly GitHubAccountService githubAccountService = new();
    private readonly LiveDiagnosticsCoordinator liveDiagnosticsCoordinator = new();
    private readonly ExamPolicyService examPolicyService = new();
    private readonly List<DebugBreakpoint> debugBreakpoints = new();
    private readonly HashSet<TabPage> pinnedTabs = new();
    private GitService? gitService;
    private readonly List<(int Start, int End, int Line, int Column)> diagnosticRanges = new();
    private readonly List<(int Start, int End, string FilePath, int Line, int Column)> searchRanges = new();
    private CancellationTokenSource? liveAnalysisCancellation;
    private readonly OutputViewModel outputViewModel = new();
    private readonly TerminalViewModel terminalViewModel = new();
    private IReadOnlyList<AgentChange>? lastAgentPlan;
    private AiChatViewModel? aiChatViewModel;
    private AiChatView? aiChatView;
    private TabControl? bottomTabs;
    private TabControl? sideTabs;
    private MenuStrip? menuStrip;
    private ToolStripMenuItem? extensionsMenu;
    private ToolStripMenuItem? recentProjectsMenu;
    private ToolStripMenuItem? aiMenu;
    private ToolStrip? toolBar;
    private Image? officialLogo;
    private Icon? officialIcon;
    private ContextMenuStrip? tabContextMenu;
    private int contextTabIndex = -1;
    private StatusStrip? statusStrip;
    private SplitContainer? mainSplit;
    private SplitContainer? editorOutputSplit;
    private Panel? activityBar;
    private readonly Dictionary<string, Button> activityButtons = new(StringComparer.Ordinal);
    private ToolStripStatusLabel? workspaceStatus;
    private ToolStripStatusLabel? languageStatus;
    // ── Nouvelles vues (maquettes) ────────────────────────────────────────────
    private ExtensionsView? extensionsViewPanel;
    private WelcomeView? welcomeViewPanel;
    private EmptyEditorView? emptyEditorViewPanel;
    // ── Compteur erreurs/warnings (maquette 195437) ───────────────────────────
    private ToolStripStatusLabel? errorCountStatus;
    private ToolStripStatusLabel? warningCountStatus;
    private readonly RichTextBox output = new() { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.FromArgb(20, 22, 27), ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None, Font = new Font("Cascadia Mono", 10) };
    private Label? outputHeader;
    private Panel? outputInputBar;
    private TextBox? outputInputBox;
    private Button? outputSendButton;
    private Button? outputStopButton;
    private Button? outputClearButton;
    private readonly ToolStripStatusLabel status = new("Prêt") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel cursorStatus = new("Ln 1, Col 1") { TextAlign = ContentAlignment.MiddleRight };
    private string? workspace;

    public Form1()
    {
        documentPersistenceService = new DocumentPersistenceService(fileService, formatService);
        settings = settingsService.Load();
        aiRouter = AiProviderFactory.Create(settings, secretStore);
        aiAgentService = new AiAgentService(router: aiRouter);
        aiChatViewModel = new AiChatViewModel(settings, router: aiRouter);
        autoSaveTimer.Tick += (_, _) => AutoSaveModifiedFiles();
        ConfigureAutoSaveTimer();
        Text = "KEYCE CODE"; Width = 1280; Height = 800; MinimumSize = new Size(900, 600);
        BackColor = Color.FromArgb(37, 40, 48); ForeColor = Color.Gainsboro; StartPosition = FormStartPosition.CenterScreen;
        officialIcon = LoadOfficialIcon();
        if (officialIcon is not null) Icon = officialIcon;
        BuildLayout();
        Shown += (_, _) => RestoreWorkbenchLayout();
        RestoreSession();
        if (settingsService.LastLoadWarning is { } warning)
            status.Text = warning;
        output.MouseDoubleClick += Output_MouseDoubleClick;
        outputViewModel.DiagnosticActivated += OpenDiagnostic;
        outputViewModel.DiagnosticsUpdated += ApplyBuildDiagnostics;
        terminalViewModel.DiagnosticActivated += OpenDiagnostic;
        debuggerService.OutputReceived += DebuggerOutputReceived;
        debuggerService.SnapshotUpdated += DebuggerSnapshotUpdated;
        FormClosing += OnFormClosing;
        scriptRunnerService.OutputReceived += ScriptOutputReceived;
        FormClosed += async (_, _) => { autoSaveTimer.Stop(); autoSaveTimer.Dispose(); liveAnalysisCancellation?.Cancel(); liveDiagnosticsCoordinator.Dispose(); outputViewModel.Stop(); terminalViewModel.Stop(); scriptRunnerService.Stop(); await debuggerService.DisposeAsync(); officialLogo?.Dispose(); officialIcon?.Dispose(); };
    }

    private void BuildLayout()
    {
        var menu = new MenuStrip { BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9F), Padding = new Padding(6, 3, 6, 3), Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        menuStrip = menu;
        var fileMenu = new ToolStripMenuItem("Fichier");
        Add(fileMenu, "Nouveau", (_, _) => NewFile(), Keys.Control | Keys.N);
        Add(fileMenu, "Nouveau projet C#…", (_, _) => CreateProject());
        Add(fileMenu, "Ouvrir…", (_, _) => OpenFile(), Keys.Control | Keys.O);
        Add(fileMenu, "Ouvrir un projet C#…", (_, _) => OpenProject());
        Add(fileMenu, "Ouvrir un dossier de projet…", (_, _) => OpenWorkspace());
        recentProjectsMenu = new ToolStripMenuItem("Projets récents");
        fileMenu.DropDownItems.Add(recentProjectsMenu);
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(fileMenu, "Enregistrer", (_, _) => SaveCurrent(), Keys.Control | Keys.S);
        Add(fileMenu, "Enregistrer tout", (_, _) => SaveAllOpenFiles(), Keys.Control | Keys.Alt | Keys.S);
        Add(fileMenu, "Enregistrer sous…", (_, _) => SaveAs(), Keys.Control | Keys.Shift | Keys.S);
        // ── Enregistrement automatique (maquette 194922) ─────────────────────
        var autoSaveItem = new ToolStripMenuItem("Enregistrement automatique")
        {
            CheckOnClick = true,
            Checked = settings.AutoSave
        };
        autoSaveItem.CheckedChanged += (_, _) =>
        {
            settings.AutoSave = autoSaveItem.Checked;
            settingsService.Save(settings);
            ConfigureAutoSaveTimer();
            status.Text = autoSaveItem.Checked ? "Enregistrement automatique activé." : "Enregistrement automatique désactivé.";
        };
        fileMenu.DropDownItems.Add(autoSaveItem);
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(fileMenu, "Fermer l’onglet", (_, _) => CloseCurrent(), Keys.Control | Keys.W);
        Add(fileMenu, "Fermer tous les onglets", (_, _) => CloseAll(), Keys.Control | Keys.Shift | Keys.W);
        Add(fileMenu, "Quitter", (_, _) => Close());
        var editMenu = new ToolStripMenuItem("Édition");
        Add(editMenu, "Annuler", (_, _) => Editor()?.Undo(), Keys.Control | Keys.Z);
        Add(editMenu, "Rétablir", (_, _) => Editor()?.Redo(), Keys.Control | Keys.Y);
        Add(editMenu, "Couper", (_, _) => Editor()?.Cut(), Keys.Control | Keys.X);
        Add(editMenu, "Copier", (_, _) => Editor()?.Copy(), Keys.Control | Keys.C);
        Add(editMenu, "Coller", (_, _) => Editor()?.Paste(), Keys.Control | Keys.V);
        Add(editMenu, "Commenter/décommenter la sélection", (_, _) => Editor()?.ToggleLineComment(), Keys.Control | Keys.OemQuestion);
        Add(editMenu, "Rechercher…", (_, _) => FindText(), Keys.Control | Keys.F);
        Add(editMenu, "Remplacer…", (_, _) => ReplaceText(), Keys.Control | Keys.H);
        Add(editMenu, "Aller à la ligne…", (_, _) => GoToLine(), Keys.Control | Keys.G);
        Add(editMenu, "Aller au symbole…", (_, _) => GoToSymbol(), Keys.Control | Keys.Shift | Keys.O);
        Add(editMenu, "Renommer le symbole…", (_, _) => RenameSymbol(), Keys.F2);
        Add(editMenu, "Trouver les références", (_, _) => FindReferences(), Keys.Shift | Keys.F12);
        Add(editMenu, "Aller à la définition", (_, _) => GoToDefinition(), Keys.F12);
        Add(editMenu, "Formater le document", (_, _) => FormatCurrent(), Keys.Control | Keys.Shift | Keys.I);
        Add(editMenu, "Rechercher dans les fichiers…", (_, _) => SearchInFiles(), Keys.Control | Keys.Shift | Keys.F);
        Add(editMenu, "Remplacer dans les fichiers…", (_, _) => ReplaceInFiles(), Keys.Control | Keys.Shift | Keys.H);
        var viewMenu = new ToolStripMenuItem("Affichage");
        Add(viewMenu, "Palette de commandes…", (_, _) => ShowCommandPalette(), Keys.Control | Keys.Shift | Keys.P);
        Add(viewMenu, "Page d'accueil", (_, _) => ShowWelcomePage());
        viewMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(viewMenu, "Thème sombre", (_, _) => SetTheme("Dark"));
        Add(viewMenu, "Thème clair", (_, _) => SetTheme("Light"));
        viewMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(viewMenu, "Afficher/masquer la barre latérale", (_, _) => ToggleSidebar(), Keys.Control | Keys.B);
        Add(viewMenu, "Afficher/masquer le panneau", (_, _) => ToggleBottomPanel(), Keys.Control | Keys.J);
        Add(viewMenu, "Terminal intégré", (_, _) => { if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false; SelectBottomTab("Terminal"); }, Keys.Control | Keys.OemPipe);
        Add(viewMenu, "Problèmes (diagnostics)", (_, _) => { if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false; SelectBottomTab("Compilation"); }, Keys.Control | Keys.Shift | Keys.M);
        viewMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(viewMenu, "Ouvrir les paramètres…", (_, _) => OpenSettingsDialog());
        Add(viewMenu, "Augmenter la taille du texte", (_, _) => AdjustEditorFontSize(1));
        Add(viewMenu, "Réduire la taille du texte", (_, _) => AdjustEditorFontSize(-1));
        Add(viewMenu, "Activer/désactiver le retour à la ligne", (_, _) => ToggleWordWrap(), Keys.Alt | Keys.Z);
        Add(viewMenu, "Tabulations : 2 espaces", (_, _) => SetTabSize(2));
        Add(viewMenu, "Tabulations : 4 espaces", (_, _) => SetTabSize(4));
        Add(viewMenu, "Tabulations : 8 espaces", (_, _) => SetTabSize(8));
        var runMenu = new ToolStripMenuItem("Exécuter"); Add(runMenu, "Lancer le fichier", async (_, _) => await RunCurrent(), Keys.F5);
        Add(runMenu, "Lancer les tests du projet", async (_, _) => await RunTestsAsync());
        Add(runMenu, "Ajouter/retirer un point d’arrêt", (_, _) => ToggleBreakpoint(), Keys.F9);
        Add(runMenu, "Démarrer le débogage", async (_, _) => await StartDebuggingAsync(), Keys.F5 | Keys.Shift);
        Add(runMenu, "Arrêter le débogage", async (_, _) => await StopDebuggingAsync());
        Add(runMenu, "Arrêter le fichier en cours", (_, _) => StopCurrentRun());
        Add(runMenu, "Envoyer une saisie au fichier…", (_, _) => SendScriptInput());
        Add(runMenu, "Gérer les profils du workspace…", (_, _) => ManageWorkspaceProfiles());
        // F5 est routé par ProcessCmdKey : il lance le fichier hors débogage
        // et continue l’exécution lorsqu’un débogage est déjà actif.
        Add(runMenu, "Continuer le débogage", async (_, _) => await ContinueDebuggingAsync());
        Add(runMenu, "Pas à pas principal", async (_, _) => await StepDebuggingAsync("over"), Keys.F10);
        Add(runMenu, "Entrer dans la fonction", async (_, _) => await StepDebuggingAsync("into"), Keys.F11);
        Add(runMenu, "Sortir de la fonction", async (_, _) => await StepDebuggingAsync("out"), Keys.Shift | Keys.F11);
        var gitMenu = new ToolStripMenuItem("Git");
        Add(gitMenu, "Actualiser l’état", async (_, _) => await RefreshGitStatusAsync());
        Add(gitMenu, "Afficher le diff", async (_, _) => await ShowGitDiffAsync(false));
        Add(gitMenu, "Afficher le diff indexé", async (_, _) => await ShowGitDiffAsync(true));
        Add(gitMenu, "Afficher l’historique", async (_, _) => await ShowGitHistoryAsync());
        Add(gitMenu, "Créer un commit…", async (_, _) => await CommitChangesAsync());
        Add(gitMenu, "Récupérer (fetch)", async (_, _) => await FetchGitAsync());
        Add(gitMenu, "Tirer les changements", async (_, _) => await PullGitAsync());
        Add(gitMenu, "Envoyer les changements", async (_, _) => await PushGitAsync());
        Add(gitMenu, "Mettre de côté (stash)…", async (_, _) => await StashGitAsync());
        Add(gitMenu, "Restaurer le stash", async (_, _) => await StashPopGitAsync());
        Add(gitMenu, "Fusionner une branche…", async (_, _) => await MergeGitAsync());
        Add(gitMenu, "Rebaser sur une branche…", async (_, _) => await RebaseGitAsync());
        Add(gitMenu, "Lister les branches", async (_, _) => await ListGitBranchesAsync());
        Add(gitMenu, "Créer une branche…", async (_, _) => await CreateGitBranchAsync());
        Add(gitMenu, "Changer de branche…", async (_, _) => await CheckoutGitBranchAsync());
        gitMenu.DropDownItems.Add(new ToolStripSeparator());
        Add(gitMenu, "Connecter un compte GitHub (facultatif)…", async (_, _) => await ConnectGitHubAsync());
        Add(gitMenu, "Gérer les comptes GitHub…", async (_, _) => await ManageGitHubAccountsAsync());
        var aiMenu = new ToolStripMenuItem("IA");
        this.aiMenu = aiMenu;
        Add(aiMenu, "Configurer Gemini/Groq…", (_, _) => ConfigureAi());
        Add(aiMenu, "Configurer Ollama…", (_, _) => ConfigureOllama());
        Add(aiMenu, "Agent : proposer une modification…", async (_, _) => await GenerateAgentPlanAsync());
        Add(aiMenu, "Agent : annuler la dernière modification", async (_, _) => await RestoreAgentPlanAsync());
        var extensionMenu = new ToolStripMenuItem("Extensions");
        extensionsMenu = extensionMenu;
        Add(extensionMenu, "Actualiser les extensions", (_, _) => RefreshExtensions());
        Add(extensionMenu, "Ouvrir le dossier des extensions", (_, _) => OpenExtensionsFolder());
        var learningMenu = new ToolStripMenuItem("Pédagogie");
        Add(learningMenu, "Activer/désactiver le mode apprentissage", (_, _) => ToggleLearningMode());
        Add(learningMenu, "Activer/désactiver le mode examen", (_, _) => ToggleExamMode());
        var helpMenu = new ToolStripMenuItem("Aide");
        Add(helpMenu, "Raccourcis clavier", (_, _) => ShowShortcuts());
        Add(helpMenu, "Registre des outils installés…", (_, _) => ShowToolRegistry());
        Add(helpMenu, "À propos de KEYCE CODE", (_, _) => ShowAbout());
        menu.Items.AddRange([fileMenu, editMenu, viewMenu, runMenu, gitMenu, aiMenu, extensionMenu, learningMenu, helpMenu]); MainMenuStrip = menu;
        commandRegistry.Register("Projet", "Compiler", CompileProject);
        commandRegistry.Register("Projet", "Exécuter le projet", RunProject);
        commandRegistry.Register("Projet", "Analyser le code", AnalyzeCurrent);
        commandRegistry.Register("IA", "Ouvrir l’assistant", () => SelectBottomTab("Assistant IA"), hiddenInExamMode: true);

        var bar = new ToolStrip { BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Gainsboro, GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 3, 6, 3), Height = 36, Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        toolBar = bar;
        officialLogo = LoadOfficialLogo();
        if (officialLogo is not null)
        {
            bar.Items.Add(new ToolStripLabel { Image = officialLogo, ImageScaling = ToolStripItemImageScaling.None, ToolTipText = "KEYCE CODE" });
            bar.Items.Add(new ToolStripSeparator());
        }
        Button(bar, "＋ Nouveau", () => NewFile()); Button(bar, "Ouvrir", OpenFile); Button(bar, "Enregistrer", SaveCurrent);
        bar.Items.Add(new ToolStripSeparator()); Button(bar, "▶ Exécuter (F5)", async () => await RunCurrent());
        Button(bar, "🔨 Compiler", CompileProject); Button(bar, "▶ Projet", RunProject);
        Button(bar, "🧪 Tests", async () => await RunTestsAsync()); Button(bar, "🔍 Analyser", AnalyzeCurrent);
        bar.Items.Add(new ToolStripSeparator());
        var commandCenter = new ToolStripButton("⌕ Commandes")
        {
            ToolTipText = "Rechercher et exécuter une commande (Ctrl+Maj+P)",
            AutoSize = true,
            Padding = new Padding(16, 0, 16, 0),
            Margin = new Padding(10, 0, 4, 0)
        };
        commandCenter.Click += (_, _) => ShowCommandPalette();
        bar.Items.Add(commandCenter);
        var account = new ToolStripButton("Compte") { Alignment = ToolStripItemAlignment.Right, ToolTipText = "Connexion GitHub facultative" };
        account.Click += async (_, _) => await ManageGitHubAccountsAsync();
        bar.Items.Add(account);

        var split = new SplitContainer { Size = new Size(1200, 700), Dock = DockStyle.Fill, SplitterDistance = 260, BackColor = Color.FromArgb(37, 40, 48), Panel1MinSize = 180, Panel2MinSize = 400 };
        mainSplit = split;
        sideTabs = new TabControl { Dock = DockStyle.Fill, Appearance = TabAppearance.Normal, BackColor = Color.FromArgb(30, 33, 40), ForeColor = Color.Gainsboro };
        sideTabs.TabPages.Add(new TabPage("Explorateur") { Controls = { explorer } });
        sideTabs.TabPages.Add(new TabPage("Recherche") { Controls = { searchView } });
        sideTabs.TabPages.Add(new TabPage("Contrôle source") { Controls = { sourceControl } });
        // ── Vue Extensions (maquette 195311) ─────────────────────────────────
        extensionsViewPanel = new ExtensionsView(extensionService);
        sideTabs.TabPages.Add(new TabPage("Extensions") { Controls = { extensionsViewPanel } });
        split.Panel1.Controls.Add(sideTabs);
        sourceControl.RefreshRequested += async () => await RefreshGitStatusAsync();
        sourceControl.StageRequested += async path => await StageGitPathAsync(path);
        sourceControl.UnstageRequested += async path => await UnstageGitPathAsync(path);
        sourceControl.DiffRequested += async (path, staged) => await ShowGitFileDiffAsync(path, staged);
        sourceControl.ConflictFileRequested += OpenGitConflictFile;
        sourceControl.ConflictResolutionRequested += async (path, resolution) => await ResolveGitConflictAsync(path, resolution);
        sourceControl.CommitRequested += async () => await CommitStagedChangesAsync();
        sourceControl.CommitWithMessageRequested += async msg => await CommitStagedChangesAsync(msg);
        searchView.SearchRequested += SearchWorkspace;
        searchView.ResultActivated += OpenSearchResult;
        explorer.FileOpenRequested += OpenPath;
        explorer.ProjectOpened += project =>
        {
            workspace = project.RootPath;
            SetProjectContext(project.RootPath);
            RememberRecentProject(project.EntryFilePath ?? project.RootPath);
            status.Text = $"Projet : {project.Name}";
        };
        explorer.ItemRenamed += UpdateOpenPaths;
        explorer.BeforeDelete += ConfirmOpenFilesBeforeDelete;
        // Le panneau inférieur contient plusieurs vues (console, terminal, IA) dont
        // les barres d'actions et les champs de saisie doivent rester entièrement
        // visibles, même lorsque la fenêtre n'est pas maximisée.
        var editorOutput = new SplitContainer { Size = new Size(900, 700), Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 520, BackColor = Color.FromArgb(37, 40, 48), Panel1MinSize = 180, Panel2MinSize = 220 };
        editorOutputSplit = editorOutput;
        ConfigureTabInteractions();
        emptyEditorViewPanel = new EmptyEditorView(officialLogo) { Visible = false };
        emptyEditorViewPanel.OpenAiRequested += () => ActivateActivity("IA");
        emptyEditorViewPanel.ShowCommandsRequested += ShowCommandPalette;
        emptyEditorViewPanel.OpenRecentRequested += () => ShowWelcomePage();
        emptyEditorViewPanel.OpenFileRequested += OpenFile;
        emptyEditorViewPanel.OpenFolderRequested += OpenWorkspace;
        emptyEditorViewPanel.OpenWelcomeRequested += ShowWelcomePage;
        tabs.ControlAdded += (_, _) => UpdateEditorEmptyState();
        tabs.ControlRemoved += (_, _) => BeginInvoke(UpdateEditorEmptyState);
        editorOutput.Panel1.Controls.Add(tabs);
        editorOutput.Panel1.Controls.Add(emptyEditorViewPanel);
        var outputPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 22, 27) };
        outputPanel.Controls.Add(output);
        outputInputBar = BuildOutputInputBar();
        outputPanel.Controls.Add(outputInputBar);
        outputHeader = new Label { Text = "  SORTIE", Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.Silver, BackColor = Color.FromArgb(30, 33, 40), Font = new Font("Segoe UI", 9, FontStyle.Bold) };
        outputPanel.Controls.Add(outputHeader);
        bottomTabs = new TabControl { Dock = DockStyle.Fill, MinimumSize = new Size(0, 220) };
        bottomTabs.TabPages.Add(new TabPage("Sortie") { Controls = { outputPanel } });
        bottomTabs.TabPages.Add(CreateWpfTab("Compilation", new OutputView { DataContext = outputViewModel }));
        bottomTabs.TabPages.Add(CreateWpfTab("Terminal", new TerminalView { DataContext = terminalViewModel }));
        aiChatView = new AiChatView { DataContext = aiChatViewModel };
        bottomTabs.TabPages.Add(CreateWpfTab("Assistant IA", aiChatView));
        editorOutput.Panel2.Controls.Add(bottomTabs); split.Panel2.Controls.Add(editorOutput);
        var strip = new StatusStrip { BackColor = Color.FromArgb(0, 104, 156), ForeColor = Color.White, Font = new Font("Segoe UI", 9F) }; strip.Items.Add(status);
        workspaceStatus = new ToolStripStatusLabel("Aucun dossier") { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(8, 0, 8, 0) };
        languageStatus = new ToolStripStatusLabel("Texte brut") { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(8, 0, 8, 0) };
        strip.Items.Add(workspaceStatus);
        strip.Items.Add(languageStatus);
        strip.Items.Add(cursorStatus);
        // ── Compteur erreurs/warnings (maquette 195437) ───────────────────────
        errorCountStatus = new ToolStripStatusLabel("⊘ 0") { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(8, 0, 8, 0), ToolTipText = "Erreurs de compilation" };
        warningCountStatus = new ToolStripStatusLabel("⚠ 0") { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(8, 0, 4, 0), ToolTipText = "Avertissements" };
        errorCountStatus.Click   += (_, _) => { if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false; SelectBottomTab("Compilation"); };
        warningCountStatus.Click += (_, _) => { if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false; SelectBottomTab("Compilation"); };
        strip.Items.Add(errorCountStatus);
        strip.Items.Add(warningCountStatus);
        statusStrip = strip;
        // ── languageStatus cliquable (maquette 195554) ────────────────────────
        languageStatus.IsLink = true;
        languageStatus.Click += (_, _) => ShowLanguagePickerMenu();
        activityBar = CreateActivityBar();
        Controls.Add(split); Controls.Add(activityBar); Controls.Add(bar); Controls.Add(menu); Controls.Add(strip);
        bar.Dock = DockStyle.Top; menu.Dock = DockStyle.Top; strip.Dock = DockStyle.Bottom;
        ApplyChromeTheme();
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedTab is { } selectedPage)
                Text = $"{selectedPage.Text} — KEYCE CODE";
            UpdateCursorStatus(Editor());
            UpdateEditorContextStatus();
            UpdateAiContext();
            explorer.SelectFile(PathOf());
        };
        // ── Page d'accueil (maquette 194828) ──────────────────────────────────
        if (settings.ShowWelcomeOnStartup)
            ShowWelcomePage();
        else
            NewFile();
        RefreshRecentProjectsMenu();
        RefreshExtensions();
        ApplyPedagogicalMode();
    }

    private static string? ResolveBrandAsset(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Brand", fileName),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", "Brand", fileName)
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static Icon? LoadOfficialIcon()
    {
        if (ResolveBrandAsset("keyce-code.ico") is { } icoPath)
        {
            try { return new Icon(icoPath); } catch { }
        }

        if (ResolveBrandAsset("keyce-code-official.jpeg") is { } jpegPath)
        {
            try
            {
                using var bmp = new Bitmap(jpegPath);
                using var resized = new Bitmap(bmp, new Size(32, 32));
                return Icon.FromHandle(resized.GetHicon());
            }
            catch { }
        }

        try
        {
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            return null;
        }
    }

    private static Image? LoadOfficialLogo()
    {
        var path = ResolveBrandAsset("keyce-code-official.jpeg");
        if (path is null) return null;

        try
        {
            using var source = Image.FromFile(path);
            return new Bitmap(source, new Size(26, 26));
        }
        catch
        {
            return null;
        }
    }

    private static Image? LoadOfficialLogoLarge()
    {
        var path = ResolveBrandAsset("keyce-code-official.jpeg");
        if (path is null) return null;

        try
        {
            using var source = Image.FromFile(path);
            return new Bitmap(source);
        }
        catch
        {
            return null;
        }
    }

    private void RestoreSession()
    {
        try
        {
            if (settings.LastWorkspace is { } root && Directory.Exists(root))
                explorer.OpenWorkspace(root);

            foreach (var path in settings.OpenFiles.Where(File.Exists))
                OpenPath(path);
            if (tabs.TabCount > 1 || tabs.SelectedTab?.Tag is not null)
                status.Text = "Session précédente restaurée.";
        }
        catch (Exception ex)
        {
            status.Text = "Session partiellement restaurée : " + ex.Message;
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (tabs.TabPages.Cast<TabPage>().Any(page => !CanClose(page)))
        {
            e.Cancel = true;
            return;
        }

        try
        {
            SaveWorkbenchLayout();
            settings.LastWorkspace = workspace is not null && Directory.Exists(workspace) ? workspace : null;
            settings.OpenFiles = tabs.TabPages.Cast<TabPage>()
                .Select(PathOf)
                .Where(path => path is not null && File.Exists(path))
                .Select(path => Path.GetFullPath(path!))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToList();
            settingsService.Save(settings);
        }
        catch (Exception ex)
        {
            status.Text = "Impossible de sauvegarder la session : " + ex.Message;
        }
    }

    private static TabPage CreateWpfTab(string title, System.Windows.Controls.UserControl view)
    {
        var host = new ElementHost { Dock = DockStyle.Fill, Child = view };
        var page = new TabPage(title);
        page.Controls.Add(host);
        return page;
    }

    private void SetProjectContext(string path)
    {
        outputViewModel.ProjectPath = path;
        var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            terminalViewModel.SetWorkingDirectory(directory);
            gitService = new GitService(directory);
            sourceControl.ClearRepository();
            _ = RefreshGitDecorationsAsync();
        }
        UpdateEditorContextStatus();
    }

    private async Task RefreshGitDecorationsAsync()
    {
        if (gitService is null) return;
        try
        {
            var snapshot = await gitService.GetStatusAsync();
            explorer.ApplyGitStatus(snapshot);
            sourceControl.ApplySnapshot(snapshot);
        }
        catch
        {
            sourceControl.ClearRepository();
            /* Un dossier peut ne pas être un dépôt Git. */
        }
    }

    private async Task RefreshGitStatusAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var snapshot = await gitService.GetStatusAsync();
            explorer.ApplyGitStatus(snapshot);
            sourceControl.ApplySnapshot(snapshot);
            SelectBottomTab("Sortie");
            output.Clear();
            output.AppendText($"Branche : {snapshot.Branch}\r\n");
            output.AppendText(snapshot.Files.Count == 0
                ? "Dépôt propre.\r\n"
                : string.Join("\r\n", snapshot.Files.Select(file => file.Display)) + "\r\n");
            status.Text = $"Git : {snapshot.Branch}, {snapshot.Files.Count} fichier(s) modifié(s).";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void OpenGitConflictFile(string relativePath)
    {
        if (gitService is null) return;
        try
        {
            var fullPath = Path.GetFullPath(Path.Combine(gitService.WorkingDirectory, relativePath));
            if (!fullPath.StartsWith(gitService.WorkingDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(fullPath, gitService.WorkingDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Le chemin du conflit sort du dépôt Git.");
            if (File.Exists(fullPath)) OpenPath(fullPath);
            else MessageBox.Show(this, $"Le fichier en conflit est introuvable :\r\n{relativePath}", "Git — conflit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — conflit", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ResolveGitConflictAsync(string relativePath, GitConflictResolution resolution)
    {
        if (gitService is null) return;
        var action = resolution switch
        {
            GitConflictResolution.Ours => "garder notre version",
            GitConflictResolution.Theirs => "garder l’autre version",
            _ => "marquer ce fichier comme résolu"
        };
        if (MessageBox.Show(this, $"Voulez-vous {action} pour « {relativePath} » ?", "Git — résolution du conflit", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        try
        {
            await gitService.ResolveConflictAsync(relativePath, resolution);
            await RefreshGitStatusAsync();
            status.Text = $"Git : conflit traité pour {relativePath}.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — résolution", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task StageGitPathAsync(string path)
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.StageAsync([path]); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — indexer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task UnstageGitPathAsync(string path)
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.UnstageAsync([path]); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — désindexer", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ShowGitFileDiffAsync(string path, bool staged)
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var diff = await gitService.GetDiffAsync(path, staged);
            SelectBottomTab("Sortie");
            output.Text = string.IsNullOrWhiteSpace(diff) ? "Aucun changement à afficher.\r\n" : diff;
            status.Text = staged ? $"Git : diff indexé de {path}." : $"Git : diff de {path}.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — diff", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task CommitStagedChangesAsync(string? inlineMessage = null)
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var message = string.IsNullOrWhiteSpace(inlineMessage)
            ? Microsoft.VisualBasic.Interaction.InputBox("Message du commit (changements indexés uniquement) :", "Git — créer un commit")
            : inlineMessage;
        if (string.IsNullOrWhiteSpace(message)) return;
        try
        {
            await gitService.CommitAsync(message);
            await RefreshGitStatusAsync();
            status.Text = "Git : commit créé à partir des changements indexés.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — commit", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ShowGitDiffAsync(bool staged)
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var diff = await gitService.GetDiffAsync(staged: staged);
            SelectBottomTab("Sortie");
            output.Text = string.IsNullOrWhiteSpace(diff) ? "Aucun changement à afficher.\r\n" : diff;
            status.Text = staged ? "Git : diff indexé affiché." : "Git : diff affiché.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ShowGitHistoryAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var history = await gitService.GetHistoryAsync();
            SelectBottomTab("Sortie");
            output.Text = history.Count == 0
                ? "Aucun commit dans ce dépôt.\r\n"
                : string.Join(Environment.NewLine, history.Select(commit =>
                    $"{commit.Hash[..Math.Min(8, commit.Hash.Length)]}  {commit.Date:yyyy-MM-dd HH:mm}  {commit.Author} — {commit.Subject}")) + Environment.NewLine;
            status.Text = $"Git : {history.Count} commit(s) affiché(s).";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void RefreshExtensions()
    {
        if (extensionsMenu is null) return;
        while (extensionsMenu.DropDownItems.Count > 2) extensionsMenu.DropDownItems.RemoveAt(2);
        try
        {
            var loaded = extensionService.Load(workspace);
            foreach (var extension in loaded)
            {
                var item = new ToolStripMenuItem(extension.Loaded ? $"✓ {extension.Name}" : $"⚠ {extension.Name}") { ToolTipText = extension.Error ?? extension.AssemblyPath };
                extensionsMenu.DropDownItems.Add(item);
            }
            foreach (var command in extensionService.Commands)
            {
                var item = new ToolStripMenuItem(command.Label);
                item.Click += (_, _) => command.Action();
                extensionsMenu.DropDownItems.Add(item);
            }
            status.Text = loaded.Count == 0 ? "Aucune extension installée." : $"Extensions : {loaded.Count} détectée(s).";
        }
        catch (Exception ex) { status.Text = "Erreur extensions : " + ex.Message; }
    }

    private void OpenExtensionsFolder()
    {
        try
        {
            Directory.CreateDirectory(extensionService.ExtensionsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", Quote(extensionService.ExtensionsDirectory)) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Extensions", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task CommitChangesAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var message = Microsoft.VisualBasic.Interaction.InputBox("Message du commit :", "Git — créer un commit");
        if (string.IsNullOrWhiteSpace(message)) return;
        try { await gitService.StageAsync(["."]); await gitService.CommitAsync(message); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ConnectGitHubAsync()
    {
        var consent = MessageBox.Show(this,
            "La connexion est facultative. KEYCE CODE va ouvrir l’authentification officielle de Git Credential Manager.\r\n\r\nAucun mot de passe ni jeton ne sera lu ou enregistré par KEYCE CODE.",
            "Connecter GitHub", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (consent != DialogResult.OK) return;
        try
        {
            status.Text = "GitHub : authentification en cours…";
            await githubAccountService.LoginAsync();
            var accounts = await githubAccountService.ListAccountsAsync();
            status.Text = accounts.Count == 0 ? "GitHub : aucun compte connecté." : $"GitHub : {accounts.Count} compte(s) connecté(s).";
            MessageBox.Show(this, accounts.Count == 0 ? "La connexion GitHub n’a pas été détectée." : $"Compte(s) disponible(s) : {string.Join(", ", accounts.Select(account => account.Login))}", "GitHub", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "GitHub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ManageGitHubAccountsAsync()
    {
        try
        {
            var accounts = await githubAccountService.ListAccountsAsync();
            if (accounts.Count == 0)
            {
                var connect = MessageBox.Show(this, "Aucun compte GitHub n’est connecté. Voulez-vous en connecter un ?", "GitHub", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (connect == DialogResult.Yes) await ConnectGitHubAsync();
                return;
            }
            var list = string.Join(Environment.NewLine, accounts.Select(account => "• " + account.Login));
            var logout = MessageBox.Show(this, $"Comptes GitHub détectés :\r\n\r\n{list}\r\n\r\nOui : déconnecter un compte\r\nNon : conserver les comptes", "Comptes GitHub", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (logout != DialogResult.Yes) return;
            var login = Microsoft.VisualBasic.Interaction.InputBox("Nom du compte à déconnecter :", "GitHub — déconnexion", accounts[0].Login);
            if (string.IsNullOrWhiteSpace(login)) return;
            await githubAccountService.LogoutAsync(login);
            status.Text = $"GitHub : {login.Trim()} déconnecté.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "GitHub", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task PullGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.PullAsync(); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task PushGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.PushAsync(); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task FetchGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.FetchAsync(); await RefreshGitStatusAsync(); status.Text = "Git : fetch terminé."; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — fetch", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task StashGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var message = Microsoft.VisualBasic.Interaction.InputBox("Message facultatif du stash :", "Git — stash");
        try { await gitService.StashPushAsync(message); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — stash", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task StashPopGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try { await gitService.StashPopAsync(); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — restaurer le stash", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task MergeGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var branch = Microsoft.VisualBasic.Interaction.InputBox("Nom de la branche à fusionner :", "Git — merge");
        if (string.IsNullOrWhiteSpace(branch)) return;
        try { await gitService.MergeAsync(branch); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — merge", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task RebaseGitAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var branch = Microsoft.VisualBasic.Interaction.InputBox("Nom de la branche de base :", "Git — rebase");
        if (string.IsNullOrWhiteSpace(branch)) return;
        try { await gitService.RebaseAsync(branch); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git — rebase", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ListGitBranchesAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var branches = await gitService.GetBranchesAsync();
            SelectBottomTab("Sortie");
            output.Clear();
            output.AppendText(string.Join("\r\n", branches.Select(branch => $"{(branch.IsCurrent ? "*" : " ")} {branch.Name}")) + "\r\n");
            status.Text = $"Git : {branches.Count} branche(s).";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task CreateGitBranchAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        var name = Microsoft.VisualBasic.Interaction.InputBox("Nom de la nouvelle branche :", "Git — créer une branche");
        if (string.IsNullOrWhiteSpace(name)) return;
        try { await gitService.CreateBranchAsync(name); await RefreshGitStatusAsync(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task CheckoutGitBranchAsync()
    {
        if (gitService is null) { status.Text = "Aucun dépôt Git ouvert."; return; }
        try
        {
            var branches = await gitService.GetBranchesAsync();
            var name = Microsoft.VisualBasic.Interaction.InputBox(
                "Branche cible (branches disponibles : " + string.Join(", ", branches.Select(branch => branch.Name)) + ") :",
                "Git — changer de branche");
            if (string.IsNullOrWhiteSpace(name)) return;
            await gitService.CheckoutAsync(name);
            await RefreshGitStatusAsync();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task GenerateAgentPlanAsync()
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            MessageBox.Show(this, "Ouvrez un dossier ou un projet avant d’utiliser l’agent.", "Agent IA", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var instruction = Microsoft.VisualBasic.Interaction.InputBox(
            "Décrivez la modification souhaitée. L’agent proposera un aperçu avant toute écriture :",
            "Agent IA — nouvelle proposition");
        if (string.IsNullOrWhiteSpace(instruction)) return;

        try
        {
            status.Text = "Agent IA : génération de la proposition…";
            var plan = await aiAgentService.GeneratePlanAsync(
                settings.OllamaEndpoint,
                settings.OllamaModel,
                root,
                instruction,
                Editor()?.Text);
            SelectBottomTab("Sortie");
            output.Clear();
            output.AppendText("PROPOSITION DE L’AGENT IA\r\n\r\n");
            foreach (var change in plan)
            {
                output.AppendText($"Fichier : {change.RelativePath} ({(change.ExistingContent is null ? "création" : "modification")})\r\n");
                output.AppendText(change.Content + "\r\n\r\n");
            }

            var answer = MessageBox.Show(
                this,
                $"L’agent propose {plan.Count} fichier(s). Voulez-vous appliquer ces modifications ?\n\nUn aperçu est affiché dans le panneau Sortie.",
                "Agent IA — confirmation obligatoire",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) { status.Text = "Proposition de l’agent refusée."; return; }
            await aiAgentService.ApplyPlanAsync(root, plan);
            lastAgentPlan = plan;
            explorer.RefreshProject();
            status.Text = $"Agent IA : {plan.Count} fichier(s) modifié(s).";
        }
        catch (Exception ex)
        {
            status.Text = "Agent IA : échec.";
            MessageBox.Show(this, ex.Message, "Agent IA", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RestoreAgentPlanAsync()
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root) || lastAgentPlan is null)
        {
            status.Text = "Aucune modification récente de l’agent à annuler.";
            return;
        }
        try
        {
            await aiAgentService.RestoreLastPlanAsync(root);
            lastAgentPlan = null;
            explorer.RefreshProject();
            status.Text = "Dernière modification de l’agent annulée.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Agent IA", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void Add(ToolStripMenuItem parent, string label, EventHandler action, Keys shortcut = Keys.None)
    {
        var item = new ToolStripMenuItem(label) { ShortcutKeys = shortcut };
        item.Click += action;
        parent.DropDownItems.Add(item);

        var category = parent.Text ?? "Général";
        var shortcutText = shortcut == Keys.None ? null : new KeysConverter().ConvertToString(shortcut);
        var hiddenInExamMode = category is "IA" or "Extensions";
        commandRegistry.Register(category, label, () => action(this, EventArgs.Empty), shortcutText, hiddenInExamMode);
    }

    private static void Add(ContextMenuStrip menu, string label, EventHandler action, Keys shortcut = Keys.None)
    {
        var item = new ToolStripMenuItem(label) { ShortcutKeys = shortcut };
        item.Click += action;
        menu.Items.Add(item);
    }
    private static void Button(ToolStrip bar, string label, Action action)
    {
        var item = new ToolStripButton(label)
        {
            AutoSize = true,
            Height = 27,
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(1, 0, 1, 0),
            DisplayStyle = ToolStripItemDisplayStyle.Text
        };
        item.Click += (_, _) => action();
        bar.Items.Add(item);
    }

    private Panel CreateActivityBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 52,
            BackColor = Color.FromArgb(24, 26, 31),
            Padding = new Padding(5, 8, 5, 8)
        };

        var primary = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent
        };
        AddActivityButton(primary, "Explorer", "▤", "Explorateur (Ctrl+Maj+E)", () => ActivateActivity("Explorer"));
        AddActivityButton(primary, "Recherche", "⌕", "Rechercher dans les fichiers (Ctrl+Maj+F)", () => ActivateActivity("Recherche"));
        AddActivityButton(primary, "Git", "⑂", "Contrôle de code source (Ctrl+Maj+G)", () => ActivateActivity("Git"));
        AddActivityButton(primary, "Exécuter", "▶", "Exécuter, compiler et déboguer", () => ActivateActivity("Exécuter"));
        AddActivityButton(primary, "Extensions", "⊞", "Extensions et commandes ajoutées", () => ActivateActivity("Extensions"));
        AddActivityButton(primary, "IA", "✦", "Assistant IA", () => ActivateActivity("IA"));

        var secondary = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            BackColor = Color.Transparent
        };
        var account = CreateActivityButton("Compte", "●", "Compte GitHub facultatif", async () => await ManageGitHubAccountsAsync());
        Button? preferences = null;
        preferences = CreateActivityButton("Préférences", "⚙", "Paramètres et préférences de KEYCE CODE", () => ShowPreferencesMenu(preferences));
        secondary.Controls.Add(account);
        secondary.Controls.Add(preferences);

        bar.Controls.Add(secondary);
        bar.Controls.Add(primary);
        return bar;
    }

    private void AddActivityButton(Control parent, string key, string glyph, string toolTip, Action action)
    {
        var button = CreateActivityButton(key, glyph, toolTip, action);
        activityButtons[key] = button;
        parent.Controls.Add(button);
    }

    private Button CreateActivityButton(string accessibleName, string glyph, string toolTip, Action action)
    {
        var button = new Button
        {
            Text = glyph,
            AccessibleName = accessibleName,
            AccessibleDescription = toolTip,
            AccessibleRole = AccessibleRole.PushButton,
            AutoSize = false,
            Size = new Size(42, 42),
            Margin = new Padding(0, 0, 0, 5),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 },
            Font = new Font("Segoe UI Symbol", 17F, FontStyle.Regular),
            Cursor = Cursors.Hand,
            TabStop = true,
            UseVisualStyleBackColor = false
        };
        var tip = new ToolTip();
        tip.SetToolTip(button, toolTip);
        button.Click += (_, _) => action();
        return button;
    }

    private void ActivateActivity(string activity, bool invokeCommand = true)
    {
        settings.ActiveActivity = activity;
        UpdateActivityButtons();

        switch (activity)
        {
            case "Explorer":
                ShowSidebarTab("Explorateur");
                break;
            case "Recherche":
                ShowSidebarTab("Recherche");
                if (invokeCommand) searchView.FocusQuery();
                break;
            case "Git":
                ShowSidebarTab("Contrôle source");
                if (invokeCommand) _ = RefreshGitStatusAsync();
                break;
            case "Exécuter":
                if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false;
                SelectBottomTab("Compilation");
                status.Text = "Zone d’exécution ouverte : compiler, tester, exécuter ou déboguer.";
                break;
            case "Extensions":
                if (examPolicyService.IsFeatureBlocked("EXTENSIONS", settings.ExamMode))
                {
                    examPolicyService.RecordEvent("BLOCKED", "Tentative d'accès aux extensions en mode examen");
                    status.Text = "Extensions bloquées en mode examen.";
                    return;
                }
                ShowSidebarTab("Extensions");
                if (invokeCommand) { RefreshExtensions(); extensionsViewPanel?.RefreshExtensions(workspace); }
                status.Text = "Extensions actualisées. Les commandes disponibles sont dans le menu Extensions et la palette.";
                break;
            case "IA":
                if (examPolicyService.IsFeatureBlocked("IA", settings.ExamMode))
                {
                    examPolicyService.RecordEvent("BLOCKED", "Tentative d'accès à l'assistant IA en mode examen");
                    status.Text = "Assistant IA bloqué en mode examen.";
                    return;
                }
                if (editorOutputSplit is not null) editorOutputSplit.Panel2Collapsed = false;
                SelectBottomTab("Assistant IA");
                break;
        }

        UpdateEditorContextStatus();
    }

    private void ShowSidebarTab(string title)
    {
        if (mainSplit is not null) mainSplit.Panel1Collapsed = false;
        var page = sideTabs?.TabPages.Cast<TabPage>().FirstOrDefault(candidate => string.Equals(candidate.Text, title, StringComparison.Ordinal));
        if (page is not null && sideTabs is not null) sideTabs.SelectedTab = page;
    }

    private void ToggleSidebar()
    {
        if (mainSplit is null) return;
        mainSplit.Panel1Collapsed = !mainSplit.Panel1Collapsed;
        status.Text = mainSplit.Panel1Collapsed ? "Barre latérale masquée." : "Barre latérale affichée.";
    }

    private void ToggleBottomPanel()
    {
        if (editorOutputSplit is null) return;
        editorOutputSplit.Panel2Collapsed = !editorOutputSplit.Panel2Collapsed;
        status.Text = editorOutputSplit.Panel2Collapsed ? "Panneau inférieur masqué." : "Panneau inférieur affiché.";
    }

    private void RestoreWorkbenchLayout()
    {
        if (mainSplit is null || editorOutputSplit is null) return;

        mainSplit.Panel1Collapsed = !settings.WorkbenchSidebarVisible;
        if (!mainSplit.Panel1Collapsed)
            mainSplit.SplitterDistance = Math.Clamp(settings.WorkbenchSidebarWidth, mainSplit.Panel1MinSize, Math.Max(mainSplit.Panel1MinSize, mainSplit.Width - mainSplit.Panel2MinSize));

        editorOutputSplit.Panel2Collapsed = !settings.WorkbenchPanelVisible;
        if (!editorOutputSplit.Panel2Collapsed)
        {
            var maximumPanelHeight = Math.Max(editorOutputSplit.Panel2MinSize, editorOutputSplit.Height - editorOutputSplit.Panel1MinSize);
            var bottomHeight = Math.Clamp(settings.WorkbenchBottomHeight, editorOutputSplit.Panel2MinSize, maximumPanelHeight);
            editorOutputSplit.SplitterDistance = Math.Max(editorOutputSplit.Panel1MinSize, editorOutputSplit.Height - bottomHeight);
        }

        ActivateActivity(settings.ActiveActivity, invokeCommand: false);
    }

    private void SaveWorkbenchLayout()
    {
        if (mainSplit is not null)
        {
            settings.WorkbenchSidebarVisible = !mainSplit.Panel1Collapsed;
            if (!mainSplit.Panel1Collapsed) settings.WorkbenchSidebarWidth = mainSplit.SplitterDistance;
        }
        if (editorOutputSplit is not null)
        {
            settings.WorkbenchPanelVisible = !editorOutputSplit.Panel2Collapsed;
            if (!editorOutputSplit.Panel2Collapsed) settings.WorkbenchBottomHeight = editorOutputSplit.Panel2.Height;
        }
    }

    private void UpdateActivityButtons()
    {
        var dark = !string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);
        var inactive = dark ? Color.FromArgb(24, 26, 31) : Color.FromArgb(232, 235, 240);
        var active = dark ? Color.FromArgb(44, 50, 60) : Color.FromArgb(207, 230, 245);
        var foreground = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        var accent = dark ? Color.FromArgb(48, 178, 232) : Color.FromArgb(0, 104, 156);

        if (activityBar is not null) activityBar.BackColor = inactive;
        foreach (var (key, button) in activityButtons)
        {
            var selected = string.Equals(key, settings.ActiveActivity, StringComparison.Ordinal);
            button.BackColor = selected ? active : inactive;
            button.ForeColor = selected ? accent : foreground;
            button.FlatAppearance.BorderColor = selected ? accent : inactive;
            button.FlatAppearance.BorderSize = selected ? 1 : 0;
        }
    }

    private void UpdateEditorContextStatus()
    {
        if (workspaceStatus is not null)
            workspaceStatus.Text = string.IsNullOrWhiteSpace(workspace) ? "Aucun dossier" : Path.GetFileName(workspace.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        if (languageStatus is not null)
        {
            var extension = (Path.GetExtension(PathOf()) ?? string.Empty).ToLowerInvariant();
            languageStatus.Text = extension switch
            {
                ".cs" => "C#",
                ".py" => "Python",
                ".js" or ".jsx" => "JavaScript",
                ".ts" or ".tsx" => "TypeScript",
                ".html" or ".htm" => "HTML",
                ".css" or ".scss" or ".less" => "CSS",
                ".php" => "PHP",
                ".java" => "Java",
                ".go" => "Go",
                ".rs" => "Rust",
                ".md" => "Markdown",
                ".json" => "JSON",
                ".yml" or ".yaml" => "YAML",
                ".sql" => "SQL",
                ".ps1" or ".psm1" => "PowerShell",
                ".sh" or ".bash" => "Bash",
                ".bat" or ".cmd" => "Batch",
                _ => "Texte brut"
            };
        }
    }

    private void ShowCommandPalette()
    {
        var commands = commandRegistry.GetPaletteEntries(settings.ExamMode).ToList();
        if (!settings.ExamMode)
            commands.AddRange(extensionService.Commands.Select(command => ($"Extension : {command.Label}", command.Action)));

        // ── Symboles dans le fichier courant ─────────────────────────────────
        var editorText = Editor()?.Text ?? string.Empty;
        var symbolList = codeSymbolService.GetSymbols(editorText);
        var symbolActions = symbolList.Select<CodeSymbol, (string, Action)>(sym => (sym.Name, () =>
        {
            var pos = GetLineStartOffset(editorText, sym.Line);
            Editor()?.Select(pos, 0);
        })).ToList();

        // ── Actions des modes spéciaux ────────────────────────────────────────
        Action<string> gotoLineAction = lineStr =>
        {
            if (int.TryParse(lineStr, out var n))
            {
                var text = Editor()?.Text ?? string.Empty;
                var pos  = GetLineStartOffset(text, n);
                Editor()?.Select(Math.Min(pos, text.Length), 0);
            }
        };
        Action<string> searchTextAction = _ => FindText();

        using var palette = new CommandPaletteForm(commands, symbolActions, gotoLineAction, searchTextAction);
        if (officialIcon is not null) palette.Icon = officialIcon;
        palette.ShowDialog(this);
    }
    private ICodeEditorSurface? Editor() => EditorOf(tabs.SelectedTab);
    private static ICodeEditorSurface? EditorOf(TabPage? page) => page?.Controls.OfType<ICodeEditorSurface>().FirstOrDefault();
    private string? PathOf(TabPage? page = null) => (page ?? tabs.SelectedTab)?.Tag as string;

    private void ConfigureTabInteractions()
    {
        tabs.DrawItem += DrawEditorTab;
        tabs.MouseDown += EditorTabs_MouseDown;

        tabContextMenu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors())
        };
        AddTabContextCommand("Épingler / Désépingler", TogglePinContextTab);
        tabContextMenu.Items.Add(new ToolStripSeparator());
        AddTabContextCommand("Fermer", CloseContextTab);
        AddTabContextCommand("Fermer les autres", () => CloseOtherTabs(contextTabIndex));
        AddTabContextCommand("Fermer à droite", () => CloseTabsToRight(contextTabIndex));
        tabContextMenu.Items.Add(new ToolStripSeparator());
        AddTabContextCommand("Fermer tous les onglets", CloseAll);
        tabs.ContextMenuStrip = tabContextMenu;
    }

    private void AddTabContextCommand(string text, Action action)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (_, _) => action();
        tabContextMenu!.Items.Add(item);
    }

    private void EditorTabs_MouseDown(object? sender, MouseEventArgs e)
    {
        var index = TabIndexAt(e.Location);
        if (index < 0) return;

        if (e.Button == MouseButtons.Right)
        {
            tabs.SelectedIndex = index;
            contextTabIndex = index;
            tabContextMenu?.Show(tabs, e.Location);
            return;
        }

        if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && CloseGlyphRect(index).Contains(e.Location)))
        {
            ClosePageAt(index);
            return;
        }

        if (e.Button == MouseButtons.Left)
            tabs.SelectedIndex = index;
    }

    private int TabIndexAt(Point location)
    {
        for (var index = 0; index < tabs.TabCount; index++)
            if (tabs.GetTabRect(index).Contains(location)) return index;
        return -1;
    }

    private Rectangle CloseGlyphRect(int index)
    {
        var tab = tabs.GetTabRect(index);
        return new Rectangle(tab.Right - 23, tab.Top + 5, 18, Math.Max(16, tab.Height - 10));
    }

    private void DrawEditorTab(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= tabs.TabPages.Count) return;
        var page = tabs.TabPages[e.Index];
        var selected  = e.Index == tabs.SelectedIndex;
        var isModified = page.Text.EndsWith(" •", StringComparison.Ordinal);
        var isPinned   = page.Text.StartsWith("📌", StringComparison.Ordinal);

        // ── Arrière-plan ──────────────────────────────────────────────────────
        var bg = selected ? Color.FromArgb(45, 49, 58) : Color.FromArgb(30, 33, 40);
        e.Graphics.FillRectangle(new SolidBrush(bg), e.Bounds);

        // ── Bordure supérieure accentuée pour l'onglet actif ─────────────────
        if (selected)
            e.Graphics.FillRectangle(new SolidBrush(Color.FromArgb(0, 122, 204)),
                new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width, 2));
        else
            e.Graphics.DrawLine(new Pen(Color.FromArgb(55, 60, 70)),
                e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

        // ── Texte (sans le • qui sera redessiné en couleur) ──────────────────
        var label = page.Text.Replace(" •", "").TrimStart();
        var textFg = selected ? Color.White : Color.FromArgb(180, 185, 195);
        var textBounds = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 34), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, label, Font, textBounds, textFg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // ── Point de modification en couleur (maquette 195437) ───────────────
        if (isModified)
        {
            var dotBounds = new Rectangle(e.Bounds.Right - 28, e.Bounds.Y, 14, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, "●", Font, dotBounds, Color.FromArgb(0, 190, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        // ── Bouton fermer × ──────────────────────────────────────────────────
        var close = CloseGlyphRect(e.Index);
        TextRenderer.DrawText(e.Graphics, "×", Font, close, Color.FromArgb(140, 145, 155),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    // ── Page d'accueil (maquette 194828) ─────────────────────────────────────
    private void ShowWelcomePage()
    {
        // Réutilise l'onglet existant s'il existe déjà
        var existing = tabs.TabPages.Cast<TabPage>().FirstOrDefault(t => string.Equals(t.Text, "Accueil", StringComparison.Ordinal));
        if (existing is not null) { tabs.SelectedTab = existing; return; }

        var dark = !string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);
        welcomeViewPanel = new WelcomeView(officialLogo, settings.RecentProjects, settings.ShowWelcomeOnStartup);
        welcomeViewPanel.ApplyTheme(dark);
        welcomeViewPanel.NewFileRequested      += () => NewFile();
        welcomeViewPanel.OpenFileRequested     += () => OpenFile();
        welcomeViewPanel.OpenFolderRequested   += () => OpenWorkspace();
        welcomeViewPanel.CloneGitRequested     += () => ActivateActivity("Git");
        welcomeViewPanel.RecentItemRequested   += path => OpenPath(path);
        welcomeViewPanel.GitHubConnectRequested += async () => await ManageGitHubAccountsAsync();
        welcomeViewPanel.ShowOnStartupChanged  += show =>
        {
            settings.ShowWelcomeOnStartup = show;
            settingsService.Save(settings);
        };

        var page = new TabPage("Accueil") { BackColor = Color.FromArgb(30, 33, 40) };
        page.Controls.Add(welcomeViewPanel);
        tabs.TabPages.Insert(0, page);
        tabs.SelectedTab = page;
        Text = "Accueil — KEYCE CODE";
    }

    // ── Sélecteur de langage (maquette 195554) ────────────────────────────────
    private void ShowLanguagePickerMenu()
    {
        var languages = new[]
        {
            "Texte brut", "C#", "C", "C++", "Python", "JavaScript", "TypeScript",
            "HTML", "CSS", "JSON", "XML", "Markdown", "SQL", "Bash", "PowerShell",
            "Java", "PHP", "Ruby", "Go", "Rust"
        };
        var menu = new ContextMenuStrip();
        foreach (var lang in languages)
        {
            var captured = lang;
            var item = new ToolStripMenuItem(lang);
            item.Click += (_, _) =>
            {
                languageStatus!.Text = captured;
                Editor()?.ApplyLanguage(captured switch
                {
                    "C#" => ".cs", "C" => ".c", "C++" => ".cpp", "Python" => ".py",
                    "JavaScript" => ".js", "TypeScript" => ".ts", "HTML" => ".html",
                    "CSS" => ".css", "JSON" => ".json", "XML" => ".xml",
                    "Markdown" => ".md", "SQL" => ".sql", "Bash" => ".sh",
                    "PowerShell" => ".ps1", "Java" => ".java", "PHP" => ".php",
                    "Ruby" => ".rb", "Go" => ".go", "Rust" => ".rs",
                    _ => ".txt"
                });
                status.Text = $"Mode de langage changé : {captured}";
            };
            menu.Items.Add(item);
        }
        // Affiche le menu juste au-dessus de la barre de statut
        if (statusStrip is not null)
            menu.Show(statusStrip, new Point(languageStatus?.Bounds.X ?? 0, 0), ToolStripDropDownDirection.AboveRight);
    }

    // ── État vide de l'éditeur (maquette 194855) ──────────────────────────────
    private void UpdateEditorEmptyState()
    {
        var empty = tabs.TabCount == 0;
        tabs.Visible = !empty;
        if (emptyEditorViewPanel is not null)
            emptyEditorViewPanel.Visible = empty;
        if (empty)
            Text = "KEYCE CODE";
    }

    // ── Menu engrenage Préférences (maquette 195140) ──────────────────────────
    private void ShowPreferencesMenu(Control? anchor)
    {
        var dark = !string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(dark ? new DarkColors() : new LightColors()),
            BackColor = dark ? Color.FromArgb(37, 40, 48) : Color.White,
            ForeColor = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40)
        };
        Add(menu, "Palette de commandes…", (_, _) => ShowCommandPalette(), Keys.Control | Keys.Shift | Keys.P);
        menu.Items.Add(new ToolStripSeparator());
        Add(menu, "Profils du workspace…", (_, _) => ManageWorkspaceProfiles());
        Add(menu, "Paramètres", (_, _) => OpenSettingsDialog());
        Add(menu, "Extensions", (_, _) => ActivateActivity("Extensions"));
        Add(menu, "Raccourcis clavier", (_, _) => ShowShortcuts());
        Add(menu, "Registre des outils installés…", (_, _) => ShowToolRegistry());
        menu.Items.Add(new ToolStripSeparator());
        var themeItem = new ToolStripMenuItem("Thèmes");
        Add(themeItem, "Thème sombre", (_, _) => SetTheme("Dark"));
        Add(themeItem, "Thème clair", (_, _) => SetTheme("Light"));
        menu.Items.Add(themeItem);
        Add(menu, "Page d'accueil", (_, _) => ShowWelcomePage());

        if (anchor is not null)
            menu.Show(anchor, new Point(anchor.Width, 0), ToolStripDropDownDirection.AboveRight);
        else
            menu.Show(Cursor.Position);
    }

    private void NewFile()
    {
        var page = new TabPage("Sans titre") { Tag = null, BackColor = Color.FromArgb(30, 33, 40) };
        var surface = new CodeEditorSurface(); AttachEditor(surface); ApplyEditorSettings(surface); surface.Modified = false;
        page.Controls.Add(surface); tabs.TabPages.Add(page); tabs.SelectedTab = page; UpdateTitle(page);
    }
    private void OpenFile()
    {
        using var dialog = new OpenFileDialog { Filter = "Tous les fichiers (*.*)|*.*|Code source|*.cs;*.py;*.js;*.html;*.css;*.json;*.txt", FilterIndex = 1 };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenPath(dialog.FileName);
    }
    private void OpenPath(string path)
    {
        var existing = tabs.TabPages.Cast<TabPage>().FirstOrDefault(t => string.Equals(PathOf(t), path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) { tabs.SelectedTab = existing; return; }
        try
        {
            var page = new TabPage(Path.GetFileName(path)) { Tag = path, BackColor = Color.FromArgb(30, 33, 40) };
            var surface = new CodeEditorSurface(); page.Controls.Add(surface); AttachEditor(surface); ApplyEditorSettings(surface); surface.ApplyLanguage(Path.GetExtension(path)); surface.Text = fileService.ReadText(path); surface.IsReadOnly = fileService.IsReadOnly(path); surface.Modified = false;
            tabs.TabPages.Add(page); tabs.SelectedTab = page; UpdateTitle(page); SetProjectContext(workspace ?? path); status.Text = surface.IsReadOnly ? $"Lecture seule : {path}" : path;
        }
        catch (Exception ex) { MessageBox.Show(this, $"Impossible d’ouvrir le fichier.\n{ex.Message}", "KeyceCode", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    private void OpenProject() => explorer.OpenProjectDialog(this);

    private void CreateProject()
    {
        using var folder = new FolderBrowserDialog { Description = "Choisissez où créer le projet C#" };
        if (folder.ShowDialog(this) != DialogResult.OK) return;
        var name = Microsoft.VisualBasic.Interaction.InputBox("Nom du projet C# :", "Nouveau projet", "MonProjet").Trim();
        if (name.Length == 0) return;
        try
        {
            var projectPath = new ProjectService().CreateCSharpProject(folder.SelectedPath, name);
            explorer.OpenProject(projectPath);
            status.Text = $"Projet créé : {name}";
        }
        catch (Exception ex) { MessageBox.Show(this, $"Impossible de créer le projet.\n{ex.Message}", "KEYCE CODE", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void OpenRecentProject(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            settings.RecentProjects.RemoveAll(item => string.Equals(item, path, StringComparison.OrdinalIgnoreCase));
            settingsService.Save(settings);
            RefreshRecentProjectsMenu();
            status.Text = "Le projet récent n’existe plus.";
            return;
        }
        try
        {
            if (Directory.Exists(path)) explorer.OpenWorkspace(path);
            else explorer.OpenProject(path);
        }
        catch (Exception ex) { MessageBox.Show(this, $"Impossible d’ouvrir le projet récent.\n{ex.Message}", "KEYCE CODE", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void RememberRecentProject(string path)
    {
        var fullPath = Path.GetFullPath(path);
        settings.RecentProjects.RemoveAll(item => string.Equals(item, fullPath, StringComparison.OrdinalIgnoreCase));
        settings.RecentProjects.Insert(0, fullPath);
        if (settings.RecentProjects.Count > 10) settings.RecentProjects.RemoveRange(10, settings.RecentProjects.Count - 10);
        settingsService.Save(settings);
        RefreshRecentProjectsMenu();
    }

    private void RefreshRecentProjectsMenu()
    {
        if (recentProjectsMenu is null) return;
        recentProjectsMenu.DropDownItems.Clear();
        var valid = settings.RecentProjects.Where(path => File.Exists(path) || Directory.Exists(path)).ToList();
        if (valid.Count == 0)
        {
            recentProjectsMenu.DropDownItems.Add(new ToolStripMenuItem("Aucun projet récent") { Enabled = false });
        }
        else
        {
            foreach (var path in valid)
            {
                var item = new ToolStripMenuItem($"{Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))} — {path}");
                item.ToolTipText = path;
                item.Click += (_, _) => OpenRecentProject(path);
                recentProjectsMenu.DropDownItems.Add(item);
            }
        }
        recentProjectsMenu.DropDownItems.Add(new ToolStripSeparator());
        var clear = new ToolStripMenuItem("Effacer l’historique");
        clear.Click += (_, _) => { settings.RecentProjects.Clear(); settingsService.Save(settings); RefreshRecentProjectsMenu(); };
        recentProjectsMenu.DropDownItems.Add(clear);
    }

    private void OpenWorkspace()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choisissez un dossier de workspace ou de projet" };
        if (dialog.ShowDialog(this) == DialogResult.OK) explorer.OpenWorkspace(dialog.SelectedPath);
    }

    private void SaveCurrent() { if (tabs.SelectedTab is { } page) SavePage(page); }

    private void ApplyEditorSettings(ICodeEditorSurface surface)
    {
        surface.ApplyAppearance(settings);
        surface.SetExamMode(settings.ExamMode);
    }

    private void AttachEditor(ICodeEditorSurface surface)
    {
        surface.CaretPositionChanged += (_, _) => UpdateCursorStatus(surface);
    }

    private void UpdateCursorStatus(ICodeEditorSurface? surface)
    {
        if (surface is null) return;
        var (line, column) = surface.CaretPosition;
        cursorStatus.Text = $"Ln {line}, Col {column}";
    }

    private void SetTheme(string theme)
    {
        settings.Theme = theme;
        settingsService.Save(settings);
        ApplyChromeTheme();
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            ApplyEditorSettings(surface);
        status.Text = $"Thème {theme switch { "Dark" => "sombre", _ => "clair" }} activé.";
    }

    private void ApplyChromeTheme()
    {
        var dark = !string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase);
        var chrome = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(232, 235, 240);
        var surface = dark ? Color.FromArgb(37, 40, 48) : Color.FromArgb(248, 249, 251);
        var text = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);

        BackColor = surface;
        ForeColor = text;
        if (menuStrip is not null)
        {
            menuStrip.BackColor = chrome;
            menuStrip.ForeColor = text;
            menuStrip.Renderer = new ToolStripProfessionalRenderer(dark ? new DarkColors() : new LightColors());
            ApplyToolStripColors(menuStrip, chrome, text);
        }
        if (toolBar is not null)
        {
            toolBar.BackColor = chrome;
            toolBar.ForeColor = text;
            toolBar.Renderer = new ToolStripProfessionalRenderer(dark ? new DarkColors() : new LightColors());
            ApplyToolStripColors(toolBar, chrome, text);
        }
        if (statusStrip is not null)
        {
            statusStrip.BackColor = dark ? Color.FromArgb(0, 104, 156) : Color.FromArgb(30, 120, 175);
            statusStrip.ForeColor = Color.White;
        }

        ApplyWinFormsColors(this, surface, text);
        explorer.ApplyTheme(dark);
        sourceControl.ApplyTheme(dark);
        aiChatView?.ApplyTheme(dark);
        extensionsViewPanel?.ApplyTheme(dark);
        welcomeViewPanel?.ApplyTheme(dark);
        emptyEditorViewPanel?.ApplyTheme(dark);
        output.BackColor = dark ? Color.FromArgb(20, 22, 27) : Color.White;
        output.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        if (outputHeader is not null)
        {
            outputHeader.BackColor = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(232, 235, 240);
            outputHeader.ForeColor = dark ? Color.Silver : Color.FromArgb(32, 35, 40);
        }
        if (outputInputBar is not null)
        {
            outputInputBar.BackColor = dark ? Color.FromArgb(30, 33, 40) : Color.FromArgb(232, 235, 240);
            outputInputBar.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        }
        if (outputInputBox is not null)
        {
            outputInputBox.BackColor = dark ? Color.FromArgb(45, 49, 58) : Color.White;
            outputInputBox.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        }
        foreach (var btn in new[] { outputSendButton, outputStopButton, outputClearButton })
        {
            if (btn is null) continue;
            btn.BackColor = dark ? Color.FromArgb(52, 57, 68) : Color.FromArgb(218, 222, 230);
            btn.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(32, 35, 40);
        }
        UpdateActivityButtons();
    }

    private void ToggleLearningMode()
    {
        settings.LearningMode = !settings.LearningMode;
        if (settings.LearningMode) settings.ExamMode = false;
        settingsService.Save(settings);
        ApplyPedagogicalMode();
        status.Text = settings.LearningMode ? "Mode apprentissage activé." : "Mode apprentissage désactivé.";
    }

    private void ToggleExamMode()
    {
        settings.ExamMode = !settings.ExamMode;
        if (settings.ExamMode) settings.LearningMode = false;
        settingsService.Save(settings);
        examPolicyService.RecordEvent(settings.ExamMode ? "EXAM_START" : "EXAM_END", $"Workspace={workspace ?? "aucun"}");
        ApplyPedagogicalMode();
        status.Text = settings.ExamMode ? "Mode examen activé : IA, extensions, terminal et presse-papiers désactivés." : "Mode examen désactivé.";
    }

    private void ApplyPedagogicalMode()
    {
        outputViewModel.LearningMode = settings.LearningMode;
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            surface.SetExamMode(settings.ExamMode);
        if (aiChatView is not null)
        {
            aiChatView.SetExamMode(settings.ExamMode);
            aiChatView.IsEnabled = !examPolicyService.IsFeatureBlocked("IA", settings.ExamMode);
        }
        if (aiMenu is not null)
            foreach (ToolStripItem item in aiMenu.DropDownItems) item.Enabled = !examPolicyService.IsFeatureBlocked("IA", settings.ExamMode);
        if (extensionsMenu is not null)
            extensionsMenu.Enabled = !examPolicyService.IsFeatureBlocked("EXTENSIONS", settings.ExamMode);
        if (activityButtons.TryGetValue("Extensions", out var extBtn))
            extBtn.Enabled = !examPolicyService.IsFeatureBlocked("EXTENSIONS", settings.ExamMode);
        if (activityButtons.TryGetValue("IA", out var aiBtn))
            aiBtn.Enabled = !examPolicyService.IsFeatureBlocked("IA", settings.ExamMode);
        var terminalPage = bottomTabs?.TabPages.Cast<TabPage>()
            .FirstOrDefault(page => string.Equals(page.Text, "Terminal", StringComparison.Ordinal));
        if (terminalPage is not null)
        {
            var blockTerminal = examPolicyService.IsFeatureBlocked("TERMINAL", settings.ExamMode);
            if (blockTerminal) terminalViewModel.Stop();
            terminalPage.Enabled = !blockTerminal;
            if (blockTerminal && bottomTabs?.SelectedTab == terminalPage)
                SelectBottomTab("Sortie");
        }
    }

    private static void ApplyWinFormsColors(Control parent, Color surface, Color text)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is MenuStrip or ToolStrip or StatusStrip) continue;
            if (child is Panel or TabControl or TabPage or SplitContainer) child.BackColor = surface;
            child.ForeColor = text;
            if (child.HasChildren) ApplyWinFormsColors(child, surface, text);
        }
    }

    private static void ApplyToolStripColors(ToolStrip strip, Color background, Color text)
    {
        foreach (ToolStripItem item in strip.Items)
        {
            item.ForeColor = text;
            item.BackColor = background;
            if (item is ToolStripDropDownItem dropDown)
                ApplyToolStripColors(dropDown.DropDown, background, text);
        }
    }

    private void AdjustEditorFontSize(double amount)
    {
        settings.EditorFontSize = Math.Clamp(settings.EditorFontSize + amount, 8, 32);
        settingsService.Save(settings);
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            ApplyEditorSettings(surface);
        status.Text = $"Taille du texte : {settings.EditorFontSize:0} pt";
    }

    private void ToggleWordWrap()
    {
        settings.WordWrap = !settings.WordWrap;
        settingsService.Save(settings);
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            ApplyEditorSettings(surface);
        status.Text = settings.WordWrap ? "Retour à la ligne activé." : "Retour à la ligne désactivé.";
    }

    private void SetTabSize(int size)
    {
        settings.TabSize = size;
        settingsService.Save(settings);
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            ApplyEditorSettings(surface);
        status.Text = $"Tabulations : {size} espaces.";
    }

    private void ShowShortcuts()
    {
        MessageBox.Show(this,
            "Ctrl+N  Nouveau fichier\nCtrl+O  Ouvrir\nCtrl+S  Enregistrer\nCtrl+Maj+S  Enregistrer sous\nCtrl+W  Fermer l’onglet\nCtrl+Z  Annuler\nCtrl+Y  Rétablir\nCtrl+F  Rechercher\nCtrl+H  Remplacer\nCtrl+G  Aller à la ligne\nCtrl+Maj+O  Aller au symbole\nF2  Renommer le symbole\nF12  Aller à la définition\nCtrl+Maj+I  Formater le document\nCtrl+Maj+F  Rechercher dans les fichiers\nCtrl+Maj+H  Remplacer dans les fichiers\nCtrl+Espace  Auto-complétion C#\nCtrl+Maj+P  Palette de commandes\nCtrl++ / Ctrl+-  Zoomer\nCtrl+0  Taille normale\nF5  Exécuter ou continuer le débogage\nMaj+F5  Démarrer le débogage\nF9  Point d’arrêt\nF10  Pas à pas principal\nF11  Entrer dans la fonction\nMaj+F11  Sortir de la fonction",
            "Raccourcis clavier — KEYCE CODE",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ManageWorkspaceProfiles()
    {
        if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
        {
            MessageBox.Show(this, "Ouvrez d’abord un dossier de workspace.", "Profils workspace", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        List<WorkspaceExecutionProfile> profiles;
        try { profiles = workspaceProfileService.Load(workspace).ToList(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Profils workspace", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var dialog = new Form
        {
            Text = "Profils Build / Run / Test / Debug",
            StartPosition = FormStartPosition.CenterParent,
            MinimumSize = new Size(820, 520),
            Size = new Size(960, 620),
            BackColor = Color.FromArgb(37, 40, 48),
            ForeColor = Color.Gainsboro,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = true,
            MinimizeBox = false
        };
        if (officialIcon is not null) dialog.Icon = officialIcon;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12), BackColor = dialog.BackColor };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Color.Gainsboro, IntegralHeight = false };

        var editorScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8, 0, 0, 0) };
        var editor = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 6, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 6; i++) editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        var name = new TextBox { Dock = DockStyle.Fill };
        var build = new TextBox { Dock = DockStyle.Fill };
        var run = new TextBox { Dock = DockStyle.Fill };
        var test = new TextBox { Dock = DockStyle.Fill };
        var debug = new TextBox { Dock = DockStyle.Fill };
        var directory = new TextBox { Dock = DockStyle.Fill };
        var fields = new[] { name, build, run, test, debug, directory };
        var labels = new[] { "Nom", "Build", "Run", "Test", "Debug", "Dossier de travail" };
        for (var i = 0; i < labels.Length; i++)
        {
            editor.Controls.Add(new Label { Text = labels[i], AutoSize = true, ForeColor = Color.Gainsboro, Anchor = AnchorStyles.Left }, 0, i);
            editor.Controls.Add(fields[i], 1, i);
        }
        editorScroll.Controls.Add(editor);

        var newButton = new Button { Text = "＋ Nouveau", Height = 36, AutoSize = true };
        var presetButton = new Button { Text = "★ Modèles…", Height = 36, AutoSize = true };
        var deleteButton = new Button { Text = "Supprimer", Height = 36, AutoSize = true };
        var activateButton = new Button { Text = "Utiliser ce profil", Height = 36, AutoSize = true };
        var saveButton = new Button { Text = "Enregistrer", Height = 36, Width = 110, DialogResult = DialogResult.OK, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        var cancelButton = new Button { Text = "Annuler", Height = 36, Width = 90, DialogResult = DialogResult.Cancel };

        var actionsBar = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 4) };
        var leftButtons = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        leftButtons.Controls.Add(newButton);
        leftButtons.Controls.Add(presetButton);
        leftButtons.Controls.Add(deleteButton);
        leftButtons.Controls.Add(activateButton);

        var rightButtons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        rightButtons.Controls.Add(cancelButton);
        rightButtons.Controls.Add(saveButton);

        actionsBar.Controls.Add(leftButtons);
        actionsBar.Controls.Add(rightButtons);

        root.Controls.Add(list, 0, 0); root.Controls.Add(editorScroll, 1, 0); root.Controls.Add(actionsBar, 0, 1); root.SetColumnSpan(actionsBar, 2);
        dialog.Controls.Add(root);
        dialog.AcceptButton = saveButton; dialog.CancelButton = cancelButton;

        void RefreshList(int selected = 0)
        {
            list.Items.Clear();
            foreach (var profile in profiles) list.Items.Add(profile.Name);
            if (list.Items.Count > 0) list.SelectedIndex = Math.Clamp(selected, 0, list.Items.Count - 1);
        }

        void LoadFields()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= profiles.Count) return;
            var profile = profiles[list.SelectedIndex];
            name.Text = profile.Name; build.Text = profile.BuildCommand; run.Text = profile.RunCommand;
            test.Text = profile.TestCommand; debug.Text = profile.DebugCommand; directory.Text = profile.WorkingDirectory ?? string.Empty;
        }

        bool ApplyFields()
        {
            if (list.SelectedIndex < 0) return true;
            if (fields.Take(5).Any(field => string.IsNullOrWhiteSpace(field.Text)))
            {
                MessageBox.Show(dialog, "Le nom et les quatre commandes sont obligatoires.", "Profil incomplet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            profiles[list.SelectedIndex] = new WorkspaceExecutionProfile(name.Text.Trim(), build.Text.Trim(), run.Text.Trim(), test.Text.Trim(), debug.Text.Trim(), string.IsNullOrWhiteSpace(directory.Text) ? null : directory.Text.Trim());
            return true;
        }

        list.SelectedIndexChanged += (_, _) => LoadFields();
        newButton.Click += (_, _) =>
        {
            if (!ApplyFields()) return;
            profiles.Add(new WorkspaceExecutionProfile($"Profil {profiles.Count + 1}", "dotnet build", "dotnet run", "dotnet test", "dotnet run"));
            RefreshList(profiles.Count - 1);
        };
        presetButton.Click += (_, _) =>
        {
            if (!ApplyFields()) return;
            var presetMenu = new ContextMenuStrip();
            foreach (var preset in WorkspaceProfileService.GetBuiltInPresets())
            {
                var item = new ToolStripMenuItem($"{preset.Name}  ({preset.RunCommand})");
                item.Click += (_, _) =>
                {
                    var uniqueName = preset.Name;
                    var suffix = 2;
                    while (profiles.Any(p => string.Equals(p.Name, uniqueName, StringComparison.OrdinalIgnoreCase)))
                        uniqueName = $"{preset.Name} ({suffix++})";
                    profiles.Add(preset with { Name = uniqueName });
                    RefreshList(profiles.Count - 1);
                };
                presetMenu.Items.Add(item);
            }
            presetMenu.Show(presetButton, new Point(0, presetButton.Height));
        };
        deleteButton.Click += (_, _) =>
        {
            if (profiles.Count == 1) { MessageBox.Show(dialog, "Conservez au moins un profil.", "Profil workspace", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var index = list.SelectedIndex; if (index < 0) return;
            profiles.RemoveAt(index); RefreshList(Math.Max(0, index - 1));
        };
        saveButton.Click += (_, _) =>
        {
            if (!ApplyFields()) return;
            try { workspaceProfileService.Save(workspace, profiles); status.Text = "Profils workspace enregistrés."; dialog.DialogResult = DialogResult.OK; }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Enregistrement impossible", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        activateButton.Click += (_, _) =>
        {
            if (!ApplyFields() || list.SelectedIndex < 0) return;
            try
            {
                workspaceProfileService.Save(workspace, profiles);
                var active = workspaceProfileService.SetActive(workspace, profiles[list.SelectedIndex].Name);
                status.Text = $"Profil workspace actif : {active}.";
                MessageBox.Show(dialog, $"Le profil « {active} » sera utilisé comme profil actif du workspace.", "Profil workspace", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Activation impossible", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        RefreshList();
        dialog.ShowDialog(this);
    }

    private void ShowWorkspaceProfiles()
    {
        if (string.IsNullOrWhiteSpace(workspace) || !Directory.Exists(workspace))
        {
            output.Text = "Ouvrez un dossier de workspace avant de consulter ses profils.";
            SelectBottomTab("Sortie");
            status.Text = "Aucun workspace ouvert.";
            return;
        }

        try
        {
            var profiles = workspaceProfileService.Load(workspace);
            var activeName = workspaceProfileService.GetActiveName(workspace);
            output.Clear();
            output.AppendText($"PROFILS DU WORKSPACE\r\n{workspace}\r\n\r\n");
            output.AppendText($"Profil actif : {activeName ?? profiles[0].Name}\r\n\r\n");
            output.AppendText($"Configuration : {workspaceProfileService.GetConfigurationPath(workspace)}\r\n\r\n");
            foreach (var profile in profiles)
            {
                output.AppendText($"[{profile.Name}]\r\n");
                output.AppendText($"  Build : {profile.BuildCommand}\r\n");
                output.AppendText($"  Run   : {profile.RunCommand}\r\n");
                output.AppendText($"  Test  : {profile.TestCommand}\r\n");
                output.AppendText($"  Debug : {profile.DebugCommand}\r\n");
                if (!string.IsNullOrWhiteSpace(profile.WorkingDirectory))
                    output.AppendText($"  Dossier : {profile.WorkingDirectory}\r\n");
                output.AppendText("\r\n");
            }

            SelectBottomTab("Sortie");
            status.Text = $"Profils workspace : {profiles.Count} profil(s).";
        }
        catch (Exception ex)
        {
            output.Text = "Impossible de charger les profils du workspace : " + ex.Message;
            SelectBottomTab("Sortie");
            status.Text = "Échec des profils workspace.";
        }
    }

    private void ShowToolRegistry()
    {
        try
        {
            var results = toolRegistryService.InspectAll();
            output.Clear();
            output.AppendText("REGISTRE DES OUTILS KEYCE CODE\r\n\r\n");
            foreach (var (provider, tool) in results)
            {
                var state = tool.IsAvailable ? "✓ disponible" : "✗ absent";
                output.AppendText($"{state} | {provider.DisplayName} ({provider.Executable})");
                if (!string.IsNullOrWhiteSpace(tool.Version)) output.AppendText($" | {tool.Version}");
                output.AppendText($"\r\n    {tool.Message}\r\n");
            }

            SelectBottomTab("Sortie");
            status.Text = $"Registre des outils : {results.Count(result => result.Status.IsAvailable)}/{results.Count} disponible(s).";
        }
        catch (Exception ex)
        {
            output.Text = "Impossible de lire le registre des outils : " + ex.Message;
            status.Text = "Échec du registre des outils.";
        }
    }

    private void ShowAbout()
    {
        using var dialog = new Form
        {
            Text = "À propos de KEYCE CODE",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MaximizeBox = true,
            MinimizeBox = false,
            ClientSize = new Size(500, 380),
            MinimumSize = new Size(440, 320),
            BackColor = Color.FromArgb(30, 33, 40),
            ForeColor = Color.Gainsboro
        };
        if (officialIcon is not null) dialog.Icon = officialIcon;

        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(16, 8, 16, 12) };
        var okButton = new Button { Text = "Fermer", DialogResult = DialogResult.OK, Width = 110, Height = 34, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) };
        bottomPanel.Controls.Add(okButton);

        var picture = new PictureBox { Dock = DockStyle.Top, Height = 140, SizeMode = PictureBoxSizeMode.Zoom, Image = LoadOfficialLogoLarge() };
        var text = new Label
        {
            Dock = DockStyle.Fill,
            Text = "KEYCE CODE\nÉditeur de code Windows\n\nÉdition, analyse, compilation, terminal et outils de développement intégrés.",
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 10.5F),
            ForeColor = Color.Gainsboro,
            Padding = new Padding(12)
        };

        dialog.Controls.Add(text);
        dialog.Controls.Add(picture);
        dialog.Controls.Add(bottomPanel);
        dialog.AcceptButton = okButton;
        dialog.CancelButton = okButton;
        dialog.ShowDialog(this);
        picture.Image?.Dispose();
    }

    private void ConfigureOllama()
    {
        OpenSettingsDialog();
    }

    private void ConfigureAi()
    {
        using var dialog = new AiSettingsDialog(settings, secretStore);
        if (officialIcon is not null) dialog.Icon = officialIcon;
        dialog.ApplyTheme(!string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        dialog.SaveSecrets();
        var models = dialog.GetModels(); settings.GeminiModel = models.GeminiModel; settings.GroqModel = models.GroqModel;
        settingsService.Save(settings); aiRouter = AiProviderFactory.Create(settings, secretStore);
        aiChatViewModel = new AiChatViewModel(settings, router: aiRouter);
        if (aiChatView is not null) aiChatView.DataContext = aiChatViewModel;
        status.Text = aiRouter.ProviderNames.Count == 0 ? "IA : aucun relais configuré." : "Configuration IA enregistrée.";
    }

    private void OpenSettingsDialog()
    {
        using var dialog = new SettingsDialog(settings);
        if (officialIcon is not null) dialog.Icon = officialIcon;
        dialog.ApplyTheme(!string.Equals(settings.Theme, "Light", StringComparison.OrdinalIgnoreCase));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        settings = dialog.GetSettings();
        settingsService.Save(settings);
        ConfigureAutoSaveTimer();
        RefreshRecentProjectsMenu();
        ApplyChromeTheme();
        foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
            ApplyEditorSettings(surface);
        ApplyPedagogicalMode();
        status.Text = "Paramètres enregistrés.";
    }

    private bool SaveAllOpenFiles()
    {
        foreach (var page in tabs.TabPages.Cast<TabPage>().ToList())
            if (EditorOf(page)?.Modified == true && !SavePage(page)) return false;
        return true;
    }

    private void ConfigureAutoSaveTimer()
    {
        autoSaveTimer.Stop();
        autoSaveTimer.Interval = Math.Clamp(settings.AutoSaveDelaySeconds, 10, 3600) * 1000;
        if (settings.AutoSave) autoSaveTimer.Start();
    }

    private void AutoSaveModifiedFiles()
    {
        foreach (var page in tabs.TabPages.Cast<TabPage>().ToList())
        {
            var editor = EditorOf(page);
            var path = PathOf(page);
            if (editor?.Modified != true || path is null || !File.Exists(path)) continue;
            try
            {
                documentPersistenceService.Save(path, editor.Text, formatCSharp: false, settings.TabSize);
                editor.Modified = false;
                UpdateTitle(page);
                status.Text = $"Auto-save : {Path.GetFileName(path)}";
            }
            catch (Exception ex) { status.Text = $"Auto-save impossible : {ex.Message}"; }
        }
    }

    private void CompileProject()
    {
        if (!TrySetProjectPath()) return;
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (!string.IsNullOrWhiteSpace(root))
        {
            var profile = workspaceProfileService.LoadActive(root);
            if (!string.Equals(profile.BuildCommand.Trim(), "dotnet build", StringComparison.OrdinalIgnoreCase))
            {
                _ = RunProfileCommandAsync(root, profile, "Build", profile.BuildCommand);
                return;
            }

            if (HasDotnetProjectIn(root) is false && PathOf() is { } activeFile)
            {
                var ext = Path.GetExtension(activeFile);
                if (!ext.Equals(".cs", StringComparison.OrdinalIgnoreCase) && languageRunnerService.ResolveCompile(activeFile) is not null)
                {
                    _ = CompileCurrentNonCSharpAsync(activeFile);
                    return;
                }
            }
        }
        SelectBottomTab("Compilation");
        if (outputViewModel.CompileCommand.CanExecute(null)) outputViewModel.CompileCommand.Execute(null);
    }

    private async Task RunProfileCommandAsync(string root, WorkspaceExecutionProfile profile, string stage, string command)
    {
        try
        {
            SelectBottomTab("Sortie");
            output.Clear();
            outputViewModel.Diagnostics.Clear();
            status.Text = $"Profil {profile.Name} : {stage} en cours…";
            var result = await workspaceTaskService.RunProfileCommandAsync(root, profile, stage, command);
            output.AppendText(result.Output);
            foreach (var diagnostic in result.Diagnostics)
                outputViewModel.Diagnostics.Add(diagnostic);
            ApplyBuildDiagnostics(result.Diagnostics);
            status.Text = result.Success
                ? $"Profil {profile.Name} : {stage} réussi."
                : $"Profil {profile.Name} : {stage} échoué.";
        }
        catch (Exception ex)
        {
            output.AppendText("\r\nErreur : " + ex.Message);
            status.Text = $"Profil {profile.Name} : échec.";
        }
    }

    private async Task RunTestsAsync()
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root))
        {
            MessageBox.Show(this, "Ouvrez un projet ou un dossier avant de lancer les tests.", "Tests", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            SelectBottomTab("Sortie");
            output.Clear();
            outputViewModel.Diagnostics.Clear();
            output.AppendText("> dotnet test\r\n\r\n");
            status.Text = "Tests en cours…";
            var activeProfile = workspaceProfileService.LoadActive(root);
            if (string.Equals(activeProfile.TestCommand.Trim(), "dotnet test", StringComparison.OrdinalIgnoreCase))
            {
                var testResult = await testService.RunAsync(root);
                output.AppendText(testResult.Output);
                foreach (var diagnostic in testResult.Diagnostics ?? [])
                    outputViewModel.Diagnostics.Add(diagnostic);
                ApplyBuildDiagnostics(testResult.Diagnostics ?? []);
                output.AppendText($"\r\nRésultat : {testResult.Passed} réussi(s), {testResult.Failed} échec(s), {testResult.Skipped} ignoré(s).\r\n");
                status.Text = testResult.Success ? $"Tests réussis : {testResult.Passed}." : $"Tests échoués : {testResult.Failed}.";
            }
            else
            {
                var profileResult = await workspaceTaskService.RunProfileTestAsync(root, activeProfile);
                output.AppendText(profileResult.Output);
                foreach (var diagnostic in profileResult.Diagnostics)
                    outputViewModel.Diagnostics.Add(diagnostic);
                ApplyBuildDiagnostics(profileResult.Diagnostics);
                status.Text = profileResult.Success ? $"Profil {activeProfile.Name} : tests réussis." : $"Profil {activeProfile.Name} : tests échoués.";
            }
        }
        catch (Exception ex)
        {
            output.AppendText("\r\nErreur : " + ex.Message);
            status.Text = "Échec des tests.";
        }
    }

    private void ToggleBreakpoint()
    {
        var file = PathOf();
        var editor = Editor();
        if (file is null || editor is null) { status.Text = "Ouvrez un fichier avant de placer un point d’arrêt."; return; }
        var line = editor.CaretPosition.Line;
        var existing = debugBreakpoints.FirstOrDefault(item => string.Equals(item.FilePath, file, StringComparison.OrdinalIgnoreCase) && item.Line == line);
        if (existing is not null) debugBreakpoints.Remove(existing);
        else debugBreakpoints.Add(new DebugBreakpoint(file, line));
        status.Text = existing is null ? $"Point d’arrêt ajouté : ligne {line}." : $"Point d’arrêt retiré : ligne {line}.";
    }

    private async Task StartDebuggingAsync()
    {
        var path = workspace ?? PathOf();
        if (string.IsNullOrWhiteSpace(path)) { status.Text = "Ouvrez un projet avant de déboguer."; return; }
        try
        {
            debuggerService.PreferredAdapterPath = settings.DebuggerPath;
            var activeProfile = workspaceProfileService.LoadActive(path);
            if (!string.Equals(activeProfile.DebugCommand.Trim(), "dotnet run", StringComparison.OrdinalIgnoreCase))
            {
                await RunProfileCommandAsync(path, activeProfile, "Debug", activeProfile.DebugCommand);
                return;
            }
            if (debuggerService.FindAdapter() is null)
            {
                MessageBox.Show(this, debuggerService.GetAdapterStatus(), "Débogueur .NET", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SaveAllOpenFiles();
            var project = outputViewModel.ResolveRunnableProject(path);
            if (string.IsNullOrWhiteSpace(project)) throw new FileNotFoundException("Aucun projet .csproj trouvé.");
            var directory = Path.GetDirectoryName(project)!;
            var projectName = Path.GetFileNameWithoutExtension(project);
            var build = await ProcessRunner.RunAsync("dotnet", $"build {Quote(project)} --nologo --verbosity quiet", directory);
            if (build.ExitCode != 0) { SelectBottomTab("Sortie"); output.Text = build.Output; status.Text = "Débogage impossible : compilation échouée."; return; }
            var dll = Directory.EnumerateFiles(Path.Combine(directory, "bin"), projectName + ".dll", SearchOption.AllDirectories)
                .Where(file => !file.Contains(Path.DirectorySeparatorChar + "ref" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                ?? throw new FileNotFoundException("Assembly compilée introuvable.");
            await debuggerService.StartAsync(dll, directory, debugBreakpoints);
            status.Text = $"Débogage démarré ({debugBreakpoints.Count} point(s) d’arrêt).";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Débogueur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task StopDebuggingAsync()
    {
        await debuggerService.StopAsync();
        status.Text = "Débogage arrêté.";
    }

    private async Task ContinueDebuggingAsync()
    {
        try { await debuggerService.ContinueAsync(); status.Text = "Débogage poursuivi."; }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private async Task StepDebuggingAsync(string mode)
    {
        try
        {
            if (mode == "into") await debuggerService.StepIntoAsync();
            else if (mode == "out") await debuggerService.StepOutAsync();
            else await debuggerService.StepOverAsync();
            status.Text = "Pas à pas demandé.";
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private void DebuggerOutputReceived(string text)
    {
        if (IsDisposed) return;
        BeginInvoke(() => { SelectBottomTab("Sortie"); output.AppendText(text); });
    }

    private void DebuggerSnapshotUpdated(DebugSnapshot snapshot)
    {
        if (IsDisposed) return;
        BeginInvoke(() =>
        {
            SelectBottomTab("Sortie");
            output.AppendText($"\r\n--- Débogueur : thread {snapshot.ThreadId} arrêté ---\r\n");
            foreach (var frame in snapshot.Frames)
                output.AppendText($"{frame.Name} — {frame.FilePath ?? "fichier inconnu"}({frame.Line},{frame.Column})\r\n");
            if (snapshot.Variables.Count > 0)
            {
                output.AppendText("Variables locales :\r\n");
                foreach (var variable in snapshot.Variables)
                    output.AppendText($"  {variable.Name} = {variable.Value}{(variable.Type is null ? "" : $" ({variable.Type})")}\r\n");
            }
            status.Text = "Programme arrêté sur un point d’arrêt.";
        });
    }

    private void RunProject()
    {
        if (!TrySetProjectPath()) return;
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (!string.IsNullOrWhiteSpace(root))
        {
            var profile = workspaceProfileService.LoadActive(root);
            if (!string.Equals(profile.RunCommand.Trim(), "dotnet run", StringComparison.OrdinalIgnoreCase))
            {
                _ = RunProfileCommandAsync(root, profile, "Run", profile.RunCommand);
                return;
            }

            if (HasDotnetProjectIn(root) is false && PathOf() is { } activeFile
                && !Path.GetExtension(activeFile).Equals(".cs", StringComparison.OrdinalIgnoreCase)
                && languageRunnerService.Resolve(activeFile) is not null)
            {
                _ = RunCurrent();
                return;
            }
        }
        SelectBottomTab("Compilation");
        if (outputViewModel.RunCommand.CanExecute(null)) outputViewModel.RunCommand.Execute(null);
    }

    private static bool HasDotnetProjectIn(string root)
    {
        try
        {
            return Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
                .Any(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                || Directory.EnumerateFiles(root, "*.sln", SearchOption.TopDirectoryOnly).Any()
                || Directory.EnumerateFiles(root, "*.slnx", SearchOption.TopDirectoryOnly).Any();
        }
        catch { return false; }
    }

    private void SelectBottomTab(string title)
    {
        if (editorOutputSplit is not null && editorOutputSplit.Panel2Collapsed)
            editorOutputSplit.Panel2Collapsed = false;
        if (bottomTabs is null) return;
        var page = bottomTabs.TabPages.Cast<TabPage>()
            .FirstOrDefault(candidate => string.Equals(candidate.Text, title, StringComparison.Ordinal));
        if (page is not null) bottomTabs.SelectedTab = page;
    }

    private bool TrySetProjectPath()
    {
        // Lancer/compiler doit suivre le document actif. Sinon, l’ancien workspace
        // reste prioritaire et F5 repart dans le mauvais dossier après ouverture d’un autre fichier.
        var path = PathOf() ?? workspace;
        if (string.IsNullOrWhiteSpace(path))
        {
            MessageBox.Show(this, "Ouvrez un projet, un dossier ou un fichier avant de compiler.", "KEYCE CODE", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        SetProjectContext(path);
        outputViewModel.SaveAllRequested -= SaveAllOpenFiles;
        outputViewModel.SaveAllRequested += SaveAllOpenFiles;
        return true;
    }
    private void SaveAs()
    {
        if (tabs.SelectedTab is not { } page) return;
        using var dialog = new SaveFileDialog { FileName = PathOf(page) is { } p ? Path.GetFileName(p) : "Sans titre.cs", Filter = "Tous les fichiers (*.*)|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) SavePage(page, dialog.FileName);
    }
    private bool SavePage(TabPage page, string? requestedPath = null)
    {
        if (EditorOf(page) is not { } editor) return false;
        var path = requestedPath ?? PathOf(page);
        if (path is null)
        {
            using var dialog = new SaveFileDialog { FileName = "NouveauFichier.cs", Filter = "Tous les fichiers (*.*)|*.*" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            path = dialog.FileName;
        }
        try
        {
            var result = documentPersistenceService.Save(path, editor.Text, settings.FormatOnSave, settings.TabSize);
            if (!string.Equals(result.Content, editor.Text, StringComparison.Ordinal)) editor.ReplaceText(result.Content);
            page.Tag = Path.GetFullPath(path);
            editor.Modified = false;
            UpdateTitle(page);
            status.Text = result.WasFormatted
                ? $"Formaté et enregistré : {path}"
                : $"Enregistré : {path}";
            if (workspace is not null) explorer.RefreshProject();
            return true;
        }
        catch (Exception ex) { MessageBox.Show(this, $"Impossible d’enregistrer.\n{ex.Message}", "KeyceCode", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
    }
    private void UpdateTitle(TabPage page)
    {
        var editor = EditorOf(page);
        var pin = pinnedTabs.Contains(page) ? "📌 " : string.Empty;
        page.Text = pin + (PathOf(page) is { } p ? Path.GetFileName(p) : "Sans titre") + (editor?.Modified == true ? " •" : "");
        if (ReferenceEquals(page, tabs.SelectedTab))
            Text = $"{page.Text} — KEYCE CODE";
        if (editor is not null) { editor.TextChanged -= OnEditorChanged; editor.TextChanged += OnEditorChanged; }
    }
    private void OnEditorChanged(object? sender, EventArgs e)
    {
        if (sender is not ICodeEditorSurface editor) return;
        var page = tabs.TabPages.Cast<TabPage>().FirstOrDefault(t => EditorOf(t) == editor); if (page is null) return;
        UpdateTitle(page);
        if (ReferenceEquals(page, tabs.SelectedTab) && aiChatViewModel is not null)
            aiChatViewModel.ContextText = editor.Text;
        editor.SetDiagnostics([]);
        ScheduleLiveAnalysis(editor);
    }

    private void ScheduleLiveAnalysis(ICodeEditorSurface editor)
    {
        var extension = Path.GetExtension(PathOf() ?? ".cs");
        if (!string.IsNullOrEmpty(extension) && !string.Equals(extension, ".cs", StringComparison.OrdinalIgnoreCase)) return;
        liveAnalysisCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        liveAnalysisCancellation = cancellation;
        _ = AnalyzeAfterPauseAsync(editor, cancellation.Token);
    }

    private async Task AnalyzeAfterPauseAsync(ICodeEditorSurface editor, CancellationToken cancellationToken)
    {
        try
        {
            var diagnostics = await liveDiagnosticsCoordinator.AnalyzeAsync(
                editor.Text,
                source => codeAnalysisService.Analyze(source),
                TimeSpan.FromMilliseconds(650),
                cancellationToken);
            if (diagnostics is null || cancellationToken.IsCancellationRequested || !ReferenceEquals(editor, Editor())) return;
            BeginInvoke(() =>
            {
                if (!cancellationToken.IsCancellationRequested && ReferenceEquals(editor, Editor()))
                {
                    editor.SetDiagnostics(diagnostics);
                    status.Text = diagnostics.Count == 0
                        ? "Analyse en direct : aucune erreur détectée."
                        : $"Analyse en direct : {diagnostics.Count} problème(s). Utilisez Analyser pour le détail.";
                }
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* L’analyse manuelle reste disponible si le code est momentanément incomplet. */ }
    }

    private void UpdateAiContext()
    {
        if (aiChatViewModel is not null && Editor() is { } editor)
            aiChatViewModel.ContextText = editor.Text;
    }

    private void UpdateOpenPaths(string oldPath, string newPath)
    {
        var directoryPrefix = oldPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var page in tabs.TabPages.Cast<TabPage>())
        {
            if (PathOf(page) is not { } path) continue;
            if (string.Equals(path, oldPath, StringComparison.OrdinalIgnoreCase)) page.Tag = newPath;
            else if (path.StartsWith(directoryPrefix, StringComparison.OrdinalIgnoreCase)) page.Tag = newPath + path[(directoryPrefix.Length - 1)..];
            else continue;
            UpdateTitle(page);
        }
    }

    private bool ConfirmOpenFilesBeforeDelete(string targetPath)
    {
        var fullTarget = Path.GetFullPath(targetPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var prefix = fullTarget + Path.DirectorySeparatorChar;
        var openPages = tabs.TabPages.Cast<TabPage>()
            .Where(page => PathOf(page) is { } path &&
                (string.Equals(Path.GetFullPath(path), fullTarget, StringComparison.OrdinalIgnoreCase) ||
                 Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        foreach (var page in openPages)
            if (!CanClose(page)) return false;
        foreach (var page in openPages) { tabs.TabPages.Remove(page); page.Dispose(); }
        if (tabs.TabCount == 0) NewFile();
        return true;
    }
    private bool CanClose(TabPage page)
    {
        if (EditorOf(page)?.Modified == true)
        {
            var answer = MessageBox.Show(this, $"Enregistrer les modifications de « {page.Text.TrimEnd(' ', '•')} » ?", "KeyceCode", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (answer == DialogResult.Cancel) return false; if (answer == DialogResult.Yes) { SavePage(page); if (EditorOf(page)?.Modified == true) return false; }
        }
        return true;
    }
    private void CloseContextTab() => ClosePageAt(contextTabIndex);

    private void TogglePinContextTab()
    {
        if (contextTabIndex < 0 || contextTabIndex >= tabs.TabPages.Count) return;
        var page = tabs.TabPages[contextTabIndex];
        if (!pinnedTabs.Add(page))
        {
            pinnedTabs.Remove(page);
            UpdateTitle(page);
            return;
        }

        var pinnedCount = tabs.TabPages.Cast<TabPage>().Count(item => pinnedTabs.Contains(item) && !ReferenceEquals(item, page));
        tabs.TabPages.Remove(page);
        tabs.TabPages.Insert(Math.Min(pinnedCount, tabs.TabCount), page);
        tabs.SelectedTab = page;
        UpdateTitle(page);
    }

    private void ClosePageAt(int index)
    {
        if (index < 0 || index >= tabs.TabPages.Count) return;
        var page = tabs.TabPages[index];
        if (!CanClose(page)) return;
        pinnedTabs.Remove(page);
        tabs.TabPages.Remove(page);
        page.Dispose();
        if (tabs.TabCount == 0) UpdateEditorEmptyState();
        else
        {
            tabs.SelectedIndex = Math.Min(index, tabs.TabCount - 1);
            if (tabs.SelectedTab is { } active) UpdateTitle(active);
        }
    }

    private void CloseCurrent() => ClosePageAt(tabs.SelectedIndex);

    private void CloseOtherTabs(int keepIndex)
    {
        if (keepIndex < 0 || keepIndex >= tabs.TabPages.Count) return;
        var pages = tabs.TabPages.Cast<TabPage>()
            .Where((page, index) => index != keepIndex && !pinnedTabs.Contains(page))
            .ToList();
        if (!CanClosePages(pages)) return;
        foreach (var page in pages)
        {
            pinnedTabs.Remove(page);
            tabs.TabPages.Remove(page);
            page.Dispose();
        }
        tabs.SelectedIndex = Math.Min(keepIndex, tabs.TabCount - 1);
        if (tabs.SelectedTab is { } active) UpdateTitle(active);
    }

    private void CloseTabsToRight(int startIndex)
    {
        if (startIndex < 0 || startIndex >= tabs.TabPages.Count) return;
        var pages = tabs.TabPages.Cast<TabPage>()
            .Skip(startIndex + 1)
            .Where(page => !pinnedTabs.Contains(page))
            .ToList();
        if (!CanClosePages(pages)) return;
        foreach (var page in pages)
        {
            pinnedTabs.Remove(page);
            tabs.TabPages.Remove(page);
            page.Dispose();
        }
        tabs.SelectedIndex = Math.Min(startIndex, tabs.TabCount - 1);
        if (tabs.SelectedTab is { } active) UpdateTitle(active);
    }

    private bool CanClosePages(IReadOnlyList<TabPage> pages)
    {
        foreach (var page in pages)
            if (!CanClose(page)) return false;
        return true;
    }

    private void CloseAll()
    {
        var pages = tabs.TabPages.Cast<TabPage>().ToList();
        // Confirmer tous les fichiers avant de retirer le moindre onglet :
        // une annulation ne doit pas produire une fermeture partielle.
        if (!CanClosePages(pages)) return;

        foreach (var page in pages)
        {
            pinnedTabs.Remove(page);
            tabs.TabPages.Remove(page);
            page.Dispose();
        }
        UpdateEditorEmptyState();
        status.Text = "Tous les onglets ont été fermés.";
    }

    private void FindText()
    {
        var editor = Editor(); if (editor is null) return;
        using var dialog = new SearchReplaceDialog(false);
        if (officialIcon is not null) dialog.Icon = officialIcon;
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Query.Length == 0) return;
        var matches = textSearchService.Find(editor.Text, dialog.Query, dialog.Options);
        var start = editor.SelectionStart + editor.SelectionLength;
        var match = matches.FirstOrDefault(item => item.Index >= start);
        if (match.Length == 0 && matches.Count > 0) match = matches[0];
        if (match.Length > 0) { editor.Select(match.Index, match.Length); editor.Focus(); }
        else status.Text = "Aucun résultat";
    }

    private void ReplaceText()
    {
        var editor = Editor();
        if (editor is null) return;
        using var dialog = new SearchReplaceDialog(true);
        if (officialIcon is not null) dialog.Icon = officialIcon;
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Query.Length == 0) return;
        var result = textSearchService.ReplaceAll(editor.Text, dialog.Query, dialog.Replacement, dialog.Options);
        if (result.Count == 0)
        {
            status.Text = "Aucun résultat à remplacer.";
            return;
        }

        editor.ReplaceText(result.Text);
        status.Text = $"{result.Count} occurrence(s) remplacée(s).";
    }

    private void GoToLine()
    {
        var editor = Editor();
        if (editor is null) return;
        var value = Microsoft.VisualBasic.Interaction.InputBox("Numéro de ligne :", "Aller à la ligne", "1");
        if (!int.TryParse(value, out var line) || line < 1)
        {
            status.Text = "Numéro de ligne invalide.";
            return;
        }

        var position = GetLineStartOffset(editor.Text, line);
        editor.Select(Math.Min(position, editor.Text.Length), 0);
        status.Text = $"Ligne {line} sélectionnée.";
    }

    private void GoToSymbol()
    {
        var editor = Editor();
        if (editor is null) return;
        var symbols = codeSymbolService.GetSymbols(editor.Text);
        if (symbols.Count == 0) { status.Text = "Aucun symbole trouvé dans ce fichier."; return; }
        using var palette = new CommandPaletteForm(symbols.Select(symbol =>
            (symbol.Display, (Action)(() => SelectEditorPosition(symbol.Line, symbol.Column)))));
        if (officialIcon is not null) palette.Icon = officialIcon;
        palette.ShowDialog(this);
    }

    private void RenameSymbol()
    {
        var editor = Editor();
        if (editor is null) return;
        var newName = Microsoft.VisualBasic.Interaction.InputBox("Nouveau nom du symbole :", "Renommer le symbole");
        if (string.IsNullOrWhiteSpace(newName)) return;
        try
        {
            var result = codeRenameService.Rename(editor.Text, editor.SelectionStart, newName.Trim());
            if (result is null) { status.Text = "Le curseur n’est pas placé sur un symbole C# renommable."; return; }
            editor.ReplaceText(result.Text);
            status.Text = result.Occurrences == 0 ? "Le symbole porte déjà ce nom." : $"Symbole renommé : {result.Occurrences} occurrence(s).";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Renommer le symbole", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void FindReferences()
    {
        var editor = Editor();
        if (editor is null) return;
        var references = codeReferenceService.FindReferences(editor.Text, editor.SelectionStart);
        output.Clear();
        if (references.Count == 0)
        {
            output.AppendText("Aucune référence C# trouvée.\r\n");
            status.Text = "Aucune référence trouvée.";
            return;
        }

        var name = references[0].Name;
        output.AppendText($"Références de {name} ({references.Count}) :\r\n");
        foreach (var reference in references)
            output.AppendText($"{PathOf() ?? "fichier courant"}:{reference.Line}:{reference.Column}\r\n");
        status.Text = $"{references.Count} référence(s) trouvée(s) pour {name}.";
    }

    private void GoToDefinition()
    {
        var editor = Editor();
        if (editor is null) return;
        var offset = Math.Clamp(editor.SelectionStart, 0, editor.Text.Length);
        var start = offset;
        while (start > 0 && (char.IsLetterOrDigit(editor.Text[start - 1]) || editor.Text[start - 1] == '_')) start--;
        var end = offset;
        while (end < editor.Text.Length && (char.IsLetterOrDigit(editor.Text[end]) || editor.Text[end] == '_')) end++;
        var name = editor.Text[start..end];
        if (name.Length == 0) { status.Text = "Aucun symbole sous le curseur."; return; }
        var symbol = codeSymbolService.GetSymbols(editor.Text).FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.Ordinal));
        if (symbol is null) { status.Text = $"Définition introuvable pour « {name} »."; return; }
        SelectEditorPosition(symbol.Line, symbol.Column);
        status.Text = $"Définition atteinte : {symbol.Kind} {symbol.Name}.";
    }

    private void FormatCurrent()
    {
        var editor = Editor();
        if (editor is null) return;
        var extension = Path.GetExtension(PathOf() ?? ".cs");
        if (!string.IsNullOrEmpty(extension) && !string.Equals(extension, ".cs", StringComparison.OrdinalIgnoreCase))
        {
            status.Text = "Le formatage automatique est disponible pour C# uniquement.";
            return;
        }

        try
        {
            var formatted = formatService.FormatCSharp(editor.Text, settings.TabSize);
            if (!string.Equals(formatted, editor.Text, StringComparison.Ordinal))
                editor.ReplaceText(formatted);
            status.Text = "Document C# formaté.";
        }
        catch (Exception ex)
        {
            status.Text = "Formatage impossible : " + ex.Message;
        }
    }

    private void SearchInFiles()
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root))
        {
            MessageBox.Show(this, "Ouvrez un dossier ou un fichier avant de rechercher dans les fichiers.", "Recherche", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        ActivateActivity("Recherche");
    }

    private void SearchWorkspace(string query, bool caseSensitive, bool regularExpression)
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root))
        {
            searchView.ShowMessage("Ouvrez un dossier ou un fichier avant de rechercher.");
            status.Text = "Recherche impossible : aucun dossier ouvert.";
            return;
        }

        try
        {
            var results = searchService.Search(root, query, caseSensitive, regularExpression);
            searchView.ShowResults(query, results);
            status.Text = results.Count == 0
                ? "Recherche terminée : aucun résultat."
                : $"Recherche terminée : {results.Count} résultat(s).";
        }
        catch (ArgumentException ex)
        {
            searchView.ShowMessage("Expression de recherche invalide : " + ex.Message);
            status.Text = "Recherche invalide.";
        }
        catch (Exception ex)
        {
            searchView.ShowMessage("Recherche impossible : " + ex.Message);
            status.Text = "Recherche impossible.";
        }
    }

    private void OpenSearchResult(SearchResult result)
    {
        OpenPath(result.FilePath);
        SelectEditorPosition(result.Line, result.Column);
        status.Text = $"Résultat ouvert : {Path.GetFileName(result.FilePath)} ({result.Line},{result.Column}).";
    }

    private void ReplaceInFiles()
    {
        var root = workspace ?? (PathOf() is { } file ? Path.GetDirectoryName(file) : null);
        if (string.IsNullOrWhiteSpace(root))
        {
            MessageBox.Show(this, "Ouvrez un dossier ou un fichier avant de remplacer dans les fichiers.", "Remplacement", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var query = Microsoft.VisualBasic.Interaction.InputBox("Texte à rechercher dans le projet :", "Remplacer dans les fichiers");
        if (string.IsNullOrEmpty(query)) return;
        var replacement = Microsoft.VisualBasic.Interaction.InputBox("Remplacer par :", "Remplacer dans les fichiers");
        try
        {
            var matches = searchService.Search(root, query);
            if (matches.Count == 0) { status.Text = "Aucun résultat à remplacer."; return; }
            var answer = MessageBox.Show(this, $"{matches.Count} ligne(s) correspondent. Remplacer dans les fichiers ?", "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) return;
            var results = searchService.ReplaceAll(root, query, replacement);
            output.Clear();
            foreach (var result in results) output.AppendText($"{result.FilePath} : {result.Occurrences} occurrence(s) remplacée(s).\r\n");
            SynchronizeOpenFilesAfterReplace(results);
            status.Text = $"Remplacement terminé : {results.Sum(result => result.Occurrences)} occurrence(s).";
            explorer.RefreshProject();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Erreur de remplacement", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void SynchronizeOpenFilesAfterReplace(IReadOnlyList<ReplacementResult> results)
    {
        var changedPaths = results.Select(result => Path.GetFullPath(result.FilePath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modifiedFiles = new List<string>();
        foreach (var page in tabs.TabPages.Cast<TabPage>())
        {
            if (PathOf(page) is not { } path || !changedPaths.Contains(Path.GetFullPath(path)) || EditorOf(page) is not { } editor)
                continue;
            if (editor.Modified)
            {
                modifiedFiles.Add(path);
                continue;
            }

            try
            {
                editor.Text = fileService.ReadText(path);
                editor.ApplyLanguage(Path.GetExtension(path));
                editor.Modified = false;
                UpdateTitle(page);
            }
            catch (Exception ex)
            {
                output.AppendText($"⚠ Impossible de recharger {path} : {ex.Message}\r\n");
            }
        }

        if (modifiedFiles.Count > 0)
        {
            output.AppendText("⚠ Fichiers ouverts avec des modifications locales non rechargés :\r\n");
            foreach (var path in modifiedFiles) output.AppendText($"  {path}\r\n");
            output.AppendText("Enregistrez ou fermez ces onglets avec attention pour éviter d’écraser le remplacement.\r\n");
        }
    }

    private void AnalyzeCurrent()
    {
        var editor = Editor();
        if (editor is null) return;

        try
        {
            var diagnostics = codeAnalysisService.Analyze(editor.Text);
            editor.SetDiagnostics(diagnostics);
            SelectBottomTab("Sortie");
            output.Clear();
            diagnosticRanges.Clear();
            searchRanges.Clear();

            if (diagnostics.Count == 0)
            {
                output.Text = "Aucune erreur ni aucun avertissement détecté.";
                status.Text = "Analyse terminée.";
                return;
            }

            foreach (var diagnostic in diagnostics)
            {
                var start = output.TextLength;
                output.AppendText($"{diagnostic.Severity} | {diagnostic.Code} | Ligne {diagnostic.Line}, Colonne {diagnostic.Column}\r\n{diagnostic.Message}\r\n\r\n");
                if (settings.LearningMode)
                    output.AppendText($"Piste : {learningHintService.GetHint(diagnostic.Code)}\r\n\r\n");
                diagnosticRanges.Add((start, output.TextLength, diagnostic.Line, diagnostic.Column));
            }

            if (settings.LearningMode)
                output.AppendText("\r\nMode apprentissage : lisez le code d’erreur, localisez la ligne indiquée et essayez une correction avant de demander l’aide de l’IA.\r\n");

            status.Text = $"Analyse terminée : {diagnostics.Count} problème(s).";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Erreur d'analyse", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Output_MouseDoubleClick(object? sender, MouseEventArgs e)
    {
        var index = output.GetCharIndexFromPosition(e.Location);
        var diagnostic = diagnosticRanges.FirstOrDefault(d => index >= d.Start && index < d.End);
        if (diagnostic.Line != 0)
        {
            SelectEditorPosition(diagnostic.Line, diagnostic.Column);
            return;
        }

        var search = searchRanges.FirstOrDefault(s => index >= s.Start && index < s.End);
        if (string.IsNullOrWhiteSpace(search.FilePath)) return;
        OpenPath(search.FilePath);
        SelectEditorPosition(search.Line, search.Column);
    }

    private void SelectEditorPosition(int line, int column)
    {
        if (line <= 0) return;

        var editor = Editor();
        if (editor is null) return;

        var position = GetLineStartOffset(editor.Text, line) + Math.Max(0, column - 1);
        editor.Select(Math.Min(position, editor.Text.Length), 0);
        editor.Focus();
        status.Text = $"Position sélectionnée : ligne {line}, colonne {column}";
    }

    private void OpenDiagnostic(BuildDiagnostic diagnostic)
    {
        var file = diagnostic.File;
        if (!Path.IsPathRooted(file) && !string.IsNullOrWhiteSpace(workspace))
            file = Path.Combine(workspace, file);
        if (File.Exists(file)) OpenPath(file);

        var editor = Editor();
        if (editor is null) return;
        var position = GetLineStartOffset(editor.Text, diagnostic.Line) + Math.Max(0, diagnostic.Column - 1);
        editor.Select(Math.Min(position, editor.Text.Length), 0);
        editor.Focus();
        status.Text = $"Erreur sélectionnée : ligne {diagnostic.Line}, colonne {diagnostic.Column}";
    }

    private void ApplyBuildDiagnostics(IReadOnlyList<BuildDiagnostic> diagnostics)
    {
        var root = workspace ?? Path.GetDirectoryName(PathOf() ?? string.Empty);
        if (string.IsNullOrWhiteSpace(root)) return;
        foreach (var page in tabs.TabPages.Cast<TabPage>())
        {
            if (PathOf(page) is not { } path || EditorOf(page) is not { } editor) continue;
            var matches = diagnostics
                .Where(diagnostic => PathsReferToSameFile(path, diagnostic.File, root))
                .Select(ToEditorDiagnostic)
                .ToArray();
            if (matches.Length > 0) editor.SetDiagnostics(matches);
        }
        // ── Mise à jour du compteur dans la barre de statut ──────────────────
        var errors   = diagnostics.Count(d => d.Severity == "error");
        var warnings = diagnostics.Count(d => d.Severity == "warning");
        if (errorCountStatus is not null)   errorCountStatus.Text   = $"⊘ {errors}";
        if (warningCountStatus is not null) warningCountStatus.Text = $"⚠ {warnings}";
    }

    private static bool PathsReferToSameFile(string openPath, string diagnosticPath, string root)
    {
        try
        {
            var candidate = Path.IsPathRooted(diagnosticPath)
                ? diagnosticPath
                : Path.Combine(root, diagnosticPath);
            return string.Equals(Path.GetFullPath(openPath), Path.GetFullPath(candidate), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
    }

    private static Diagnostic ToEditorDiagnostic(BuildDiagnostic diagnostic) => new()
    {
        Code = diagnostic.Code,
        Message = diagnostic.Message,
        Severity = diagnostic.Severity,
        Line = Math.Max(1, diagnostic.Line),
        Column = Math.Max(1, diagnostic.Column),
        EndLine = Math.Max(1, diagnostic.Line),
        EndColumn = Math.Max(diagnostic.Column + 1, diagnostic.Column)
    };

    private static int GetLineStartOffset(string text, int lineNumber)
    {
        if (lineNumber <= 1) return 0;
        var currentLine = 1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            currentLine++;
            if (currentLine == lineNumber) return i + 1;
        }
        return text.Length;
    }

    private Panel BuildOutputInputBar()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(6, 4, 6, 4), BackColor = Color.FromArgb(30, 33, 40) };
        var label = new Label { Text = "Entrée (stdin) :", Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 4, 6, 0) };
        outputInputBox = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Enabled = false };
        outputInputBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SendOutputBarInput();
        };

        outputSendButton = new Button { Text = "Envoyer", Dock = DockStyle.Right, Width = 76, FlatStyle = FlatStyle.Flat, Enabled = false };
        outputSendButton.FlatAppearance.BorderSize = 0;
        outputSendButton.Click += (_, _) => SendOutputBarInput();

        outputStopButton = new Button { Text = "■ Arrêter", Dock = DockStyle.Right, Width = 84, FlatStyle = FlatStyle.Flat, Enabled = false };
        outputStopButton.FlatAppearance.BorderSize = 0;
        outputStopButton.Click += (_, _) => StopCurrentRun();

        outputClearButton = new Button { Text = "Effacer", Dock = DockStyle.Right, Width = 72, FlatStyle = FlatStyle.Flat };
        outputClearButton.FlatAppearance.BorderSize = 0;
        outputClearButton.Click += (_, _) =>
        {
            output.Clear();
            diagnosticRanges.Clear();
            searchRanges.Clear();
        };

        bar.Controls.Add(outputInputBox);
        bar.Controls.Add(label);
        bar.Controls.Add(outputSendButton);
        bar.Controls.Add(outputStopButton);
        bar.Controls.Add(outputClearButton);
        return bar;
    }

    private void SendOutputBarInput()
    {
        if (outputInputBox is null || !scriptRunnerService.IsRunning) return;
        var text = outputInputBox.Text;
        outputInputBox.Clear();
        output.AppendText(text + "\r\n");
        scriptRunnerService.SendInput(text);
    }

    private void UpdateScriptControlsState(bool running)
    {
        if (outputInputBox is not null) outputInputBox.Enabled = running;
        if (outputSendButton is not null) outputSendButton.Enabled = running;
        if (outputStopButton is not null) outputStopButton.Enabled = running;
    }

    private async Task CompileCurrentNonCSharpAsync(string file)
    {
        if (tabs.SelectedTab is not { } page || !SavePage(page)) return;
        var command = languageRunnerService.ResolveCompile(file);
        if (command is null)
        {
            SelectBottomTab("Sortie");
            output.Text = $"La compilation séparée n’est pas requise pour {Path.GetExtension(file)}. Utilisez F5 pour exécuter.";
            status.Text = "Compilation non requise.";
            return;
        }

        var missing = languageRunnerService.CheckTools(command).Where(t => !t.IsAvailable).ToArray();
        if (missing.Length > 0)
        {
            SelectBottomTab("Sortie");
            output.Text = "Compilation impossible : outil(s) manquant(s)\r\n\r\n"
                + string.Join(Environment.NewLine, missing.Select(tool => $"• {tool.Message}"));
            status.Text = "Outil manquant.";
            return;
        }

        await RunScriptAsync(command, file, isCompileOnly: true);
    }

    private async Task RunCurrent()
    {
        var editor = Editor(); if (editor is null) return;
        if (PathOf() is null) { SaveCurrent(); if (PathOf() is null) return; }
        SaveCurrent(); var file = PathOf()!; var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext == ".cs" && TrySetProjectPath())
        {
            SelectBottomTab("Compilation");
            if (outputViewModel.RunCommand.CanExecute(null)) outputViewModel.RunCommand.Execute(null);
            return;
        }

        if (previewService.CanPreview(ext))
        {
            try
            {
                var previewPath = previewService.CreatePreviewFile(file, editor.Text);
                Process.Start(new ProcessStartInfo(previewPath) { UseShellExecute = true });
                SelectBottomTab("Sortie");
                output.Text = $"Aperçu ouvert dans le navigateur : {previewPath}";
                status.Text = "Aperçu ouvert.";
            }
            catch (Exception ex)
            {
                SelectBottomTab("Sortie");
                output.Text = $"Impossible d’ouvrir l’aperçu : {ex.Message}";
                status.Text = "Échec de l’aperçu.";
            }
            return;
        }

        var command = languageRunnerService.Resolve(file);
        if (command is null)
        {
            SelectBottomTab("Sortie");
            output.Text = $"Aucun exécuteur configuré pour {ext}.\r\nExtensions prises en charge : {string.Join(", ", languageRunnerService.SupportedExtensions.OrderBy(value => value))}.";
            status.Text = "Extension non prise en charge.";
            return;
        }

        var toolStatuses = languageRunnerService.CheckTools(command);
        var missingTools = toolStatuses.Where(tool => !tool.IsAvailable).ToArray();
        if (missingTools.Length > 0)
        {
            SelectBottomTab("Sortie");
            output.Text = "Exécution impossible : outil(s) manquant(s)\r\n\r\n"
                + string.Join(Environment.NewLine, missingTools.Select(tool => $"• {tool.Message}"))
                + "\r\n\r\nInstallez l’outil ou vérifiez Aide → Registre des outils installés.";
            status.Text = "Outil manquant.";
            return;
        }

        await RunScriptAsync(command, file);
    }

    private async Task RunScriptAsync(LanguageCommand command, string file, bool isCompileOnly = false)
    {
        if (scriptRunnerService.IsRunning)
        {
            SelectBottomTab("Sortie");
            status.Text = "Un programme est déjà en cours d’exécution. Arrêtez-le d’abord.";
            return;
        }

        SelectBottomTab("Sortie");
        output.Clear();
        diagnosticRanges.Clear();
        searchRanges.Clear();
        outputViewModel.Diagnostics.Clear();
        Editor()?.SetDiagnostics([]);

        var actionLabel = isCompileOnly ? "Compilation" : "Exécution";
        output.AppendText($"> [{command.Language}] {command.Executable} {command.Arguments}\r\n\r\n");
        status.Text = $"{actionLabel} ({command.Language}) en cours…";
        UpdateScriptControlsState(running: true);

        var captured = new System.Text.StringBuilder();
        void Capture(string text, OutputKind _)
        {
            lock (captured)
            {
                if (captured.Length < 250_000) captured.Append(text);
            }
        }

        scriptRunnerService.OutputReceived += Capture;
        try
        {
            var exitCode = await scriptRunnerService.RunAsync(command, Path.GetDirectoryName(file)!);
            output.AppendText($"\r\n[{actionLabel} terminée avec le code {exitCode}]");
            status.Text = exitCode == 0 ? $"{actionLabel} ({command.Language}) terminée." : $"Échec ({command.Language}, code {exitCode})";

            string allOutput;
            lock (captured) allOutput = captured.ToString();
            var diagnostics = BuildDiagnosticParser.Parse(allOutput, file);
            if (diagnostics.Count > 0)
            {
                foreach (var diag in diagnostics)
                    outputViewModel.Diagnostics.Add(diag);
                ApplyBuildDiagnostics(diagnostics);
            }
        }
        catch (Exception ex)
        {
            output.AppendText($"Erreur : {ex.Message}");
            status.Text = $"Échec de l’{actionLabel.ToLowerInvariant()}";
        }
        finally
        {
            scriptRunnerService.OutputReceived -= Capture;
            UpdateScriptControlsState(running: false);
        }
    }

    private void ScriptOutputReceived(string text, OutputKind kind)
    {
        if (IsDisposed) return;
        BeginInvoke(() => output.AppendText(text));
    }

    private void StopCurrentRun()
    {
        if (!scriptRunnerService.IsRunning) { status.Text = "Aucun fichier en cours d’exécution."; return; }
        scriptRunnerService.Stop();
        status.Text = "Arrêt du fichier demandé.";
    }

    private void SendScriptInput()
    {
        if (!scriptRunnerService.IsRunning) { status.Text = "Aucun fichier interactif en cours."; return; }
        var text = Microsoft.VisualBasic.Interaction.InputBox("Texte à envoyer au programme :", "Entrée du programme");
        if (text.Length > 0) scriptRunnerService.SendInput(text);
    }
    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";
    private static async Task<(string, string)> CSharpCommand(string file)
    {
        var dir = Path.GetDirectoryName(file)!; var project = Directory.GetFiles(dir, "*.csproj").FirstOrDefault();
        if (project is not null) return ("dotnet", $"run --project {Quote(project)}");
        var temp = Path.Combine(Path.GetTempPath(), "KeyceCodeRun", Path.GetFileNameWithoutExtension(file)); Directory.CreateDirectory(temp);
        await File.WriteAllTextAsync(Path.Combine(temp, "Runner.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>");
        File.Copy(file, Path.Combine(temp, "Program.cs"), true); return ("dotnet", $"run --project {Quote(Path.Combine(temp, "Runner.csproj"))}");
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            if (debuggerService.IsRunning) _ = ContinueDebuggingAsync();
            else _ = RunCurrent();
            return true;
        }
        if (settings.ExamMode && (keyData == (Keys.Control | Keys.C) || keyData == (Keys.Control | Keys.X) || keyData == (Keys.Control | Keys.V)))
        {
            status.Text = "Presse-papiers désactivé en mode examen.";
            return true;
        }
        if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add)) { AdjustEditorFontSize(1); return true; }
        if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract)) { AdjustEditorFontSize(-1); return true; }
        if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0))
        {
            settings.EditorFontSize = 13;
            settingsService.Save(settings);
            foreach (var surface in tabs.TabPages.Cast<TabPage>().SelectMany(page => page.Controls.OfType<ICodeEditorSurface>()))
                ApplyEditorSettings(surface);
            status.Text = "Taille du texte réinitialisée : 13 pt";
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    private sealed class DarkColors : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(60, 64, 72); public override Color MenuItemSelected => Color.FromArgb(55, 60, 70);
        public override Color MenuItemBorder => Color.FromArgb(70, 75, 85); public override Color ToolStripDropDownBackground => Color.FromArgb(30, 33, 40);
        public override Color ImageMarginGradientBegin => Color.FromArgb(30, 33, 40); public override Color ImageMarginGradientMiddle => Color.FromArgb(30, 33, 40);
        public override Color ImageMarginGradientEnd => Color.FromArgb(30, 33, 40); public override Color ToolStripGradientBegin => Color.FromArgb(30, 33, 40);
        public override Color ToolStripGradientMiddle => Color.FromArgb(30, 33, 40); public override Color ToolStripGradientEnd => Color.FromArgb(30, 33, 40);
    }

    private sealed class LightColors : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(190, 196, 205);
        public override Color MenuItemSelected => Color.FromArgb(214, 228, 244);
        public override Color MenuItemBorder => Color.FromArgb(170, 182, 198);
        public override Color ToolStripDropDownBackground => Color.FromArgb(248, 249, 251);
        public override Color ImageMarginGradientBegin => Color.FromArgb(232, 235, 240);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(232, 235, 240);
        public override Color ImageMarginGradientEnd => Color.FromArgb(232, 235, 240);
        public override Color ToolStripGradientBegin => Color.FromArgb(232, 235, 240);
        public override Color ToolStripGradientMiddle => Color.FromArgb(232, 235, 240);
        public override Color ToolStripGradientEnd => Color.FromArgb(232, 235, 240);
    }
}
