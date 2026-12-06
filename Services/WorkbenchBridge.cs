using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using KeyceCode.Models;

namespace KeyceCode.Services;

/// <summary>
/// Pont JSON asynchrone entre le frontend WebView2 (Monaco + Codicons) et les services C# métier.
/// </summary>
public sealed class WorkbenchBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private readonly SettingsService settingsService = new();
    private readonly FileService fileService = new();
    private readonly ProjectService projectService = new();
    private readonly PreviewService previewService = new();
    private readonly SearchService searchService = new();
    private readonly LanguageRunnerService languageRunner = new();
    private readonly CompilerService compilerService = new();
    private readonly ScriptRunnerService scriptRunnerService = new();
    private readonly GitHubAccountService gitHubAccountService = new();
    private readonly ExamPolicyService examPolicyService = new();
    private readonly LearningHintService learningHintService = new();
    private readonly ExtensionService extensionService = new();
    private readonly ISecretStore secretStore = new FallbackSecretStore(new WindowsCredentialStore(), new DpapiSecretStore());
    private readonly TerminalService terminalService = new();
    private readonly DebuggerService debuggerService = new();
    private readonly TestService testService = new();
    private readonly FormatService formatService = new();
    private readonly CodeSymbolService codeSymbolService = new();
    private readonly CodeRenameService codeRenameService = new();
    private readonly CodeReferenceService codeReferenceService = new();
    private readonly CodeAnalysisService codeAnalysisService = new();
    private readonly AutoCompleteService autoCompleteService = new();
    private readonly LiveDiagnosticsCoordinator liveDiagnosticsCoordinator = new();
    private readonly WorkspaceTaskService workspaceTaskService = new();
    private readonly WorkspaceProfileService workspaceProfileService = new();
    private readonly ToolRegistryService toolRegistryService = new();
    private readonly DocumentPersistenceService documentPersistenceService;
    private AiAgentService? aiAgentService;
    private IReadOnlyList<AgentChange>? lastGeneratedPlan;

    private readonly Action<string> postMessage;
    private readonly Func<string, object?> windowAction;
    private AppSettings settings;
    private string? currentWorkspace;
    private GitService? gitService;

    public WorkbenchBridge(Action<string> postMessage, Func<string, object?> windowAction)
    {
        this.postMessage = postMessage;
        this.windowAction = windowAction;
        settings = settingsService.Load();
        documentPersistenceService = new DocumentPersistenceService(fileService, formatService);

        terminalService.OutputReceived += (text, kind) =>
        {
            EmitEvent("terminal/output", new { text, kind = kind.ToString() });
        };

        compilerService.OutputReceived += (text, kind) =>
        {
            EmitEvent("output/append", new { text, kind = kind.ToString() });
        };

        scriptRunnerService.OutputReceived += (text, kind) =>
        {
            EmitEvent("output/append", new { text, kind = kind.ToString() });
        };

        debuggerService.OutputReceived += text =>
        {
            EmitEvent("debug/output", new { text });
        };

        debuggerService.SnapshotUpdated += snapshot =>
        {
            EmitEvent("debug/snapshot", new
            {
                threadId = snapshot.ThreadId,
                frames = snapshot.Frames.Select(f => new { f.Name, filePath = f.FilePath, f.Line, f.Column, f.Id }).ToArray(),
                variables = snapshot.Variables.Select(v => new { v.Name, v.Value, type = v.Type }).ToArray()
            });
        };
    }

    public async Task HandleRawMessageAsync(string json)
    {
        JsonObject? doc;
        try
        {
            // WebView2 exposes a message posted as a JavaScript string through
            // WebMessageAsJson as a JSON string literal.  Accept both the normal
            // object envelope and that string-wrapped envelope so the bridge has
            // one stable contract regardless of the WebView2 host call used.
            var root = JsonNode.Parse(json);
            if (root is JsonValue value && value.TryGetValue<string>(out var wrappedJson))
                root = JsonNode.Parse(wrappedJson);

            doc = root as JsonObject;
        }
        catch
        {
            return;
        }

        if (doc is null) return;
        var id = doc["id"]?.GetValue<string>();
        var method = doc["method"]?.GetValue<string>() ?? string.Empty;
        var payload = doc["params"] as JsonObject ?? new JsonObject();

        try
        {
            var result = await DispatchAsync(method, payload);
            if (!string.IsNullOrEmpty(id))
            {
                postMessage(JsonSerializer.Serialize(new { id, ok = true, result }, JsonOptions));
            }
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(id))
            {
                postMessage(JsonSerializer.Serialize(new { id, ok = false, error = ex.Message }, JsonOptions));
            }
        }
    }

    private void EmitEvent(string eventName, object data)
    {
        postMessage(JsonSerializer.Serialize(new { @event = eventName, data }, JsonOptions));
    }

    private async Task<object?> DispatchAsync(string method, JsonObject p)
    {
        switch (method)
        {
            case "window/minimize":
            case "window/maximize":
            case "window/close":
            case "window/drag":
                return windowAction(method);

            case "app/init":
                return await InitializeAsync();

            case "settings/update":
                return UpdateSettings(p);

            case "workspace/pickFolder":
                return OpenFolder(windowAction("dialog/pickFolder") as string);

            case "workspace/pickFile":
                return ReadFileResponse(windowAction("dialog/pickFile") as string);

            case "workspace/openFolder":
                return OpenFolder(p["path"]?.GetValue<string>());

            case "workspace/listTree":
                return ListDirectoryTree(p["path"]?.GetValue<string>() ?? currentWorkspace);

            case "workspace/newFile":
            {
                var dir = p["directory"]?.GetValue<string>() ?? currentWorkspace ?? Environment.CurrentDirectory;
                var name = p["name"]?.GetValue<string>() ?? "nouveau.txt";
                var created = fileService.CreateFile(dir, name);
                return new { path = created.FullPath, name = created.Name, content = string.Empty };
            }

            case "workspace/newFolder":
            {
                var dir = p["directory"]?.GetValue<string>() ?? currentWorkspace ?? Environment.CurrentDirectory;
                var name = p["name"]?.GetValue<string>() ?? "nouveau-dossier";
                var createdPath = fileService.CreateDirectory(dir, name);
                return new { path = createdPath };
            }

            case "workspace/rename":
            {
                var path = p["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Chemin manquant.");
                var newName = p["newName"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom manquant.");
                return new { path = fileService.Rename(path, newName) };
            }

            case "workspace/delete":
            {
                var path = p["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Chemin manquant.");
                fileService.Delete(path, recursive: true);
                return new { deleted = true };
            }

            case "file/read":
                return ReadFileResponse(p["path"]?.GetValue<string>());

            case "file/save":
            {
                var path = p["path"]?.GetValue<string>();
                var content = p["content"]?.GetValue<string>() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(path))
                {
                    path = windowAction($"dialog/saveFile|{p["suggestedName"]?.GetValue<string>() ?? "sans-titre.txt"}") as string;
                    if (string.IsNullOrWhiteSpace(path)) return new { saved = false, cancelled = true };
                }
                var result = documentPersistenceService.Save(path, content, settings.FormatOnSave, settings.TabSize);
                return new { saved = true, path, name = Path.GetFileName(path), content = result.Content, wasFormatted = result.WasFormatted };
            }

            case "search/inFiles":
            {
                if (string.IsNullOrWhiteSpace(currentWorkspace) || !Directory.Exists(currentWorkspace))
                    return Array.Empty<object>();
                var query = p["query"]?.GetValue<string>() ?? string.Empty;
                if (string.IsNullOrEmpty(query)) return Array.Empty<object>();
                var caseSensitive = p["caseSensitive"]?.GetValue<bool>() ?? false;
                var regex = p["regex"]?.GetValue<bool>() ?? false;
                var results = searchService.Search(currentWorkspace, query, caseSensitive, regex, 500);
                return results.Select(r => new
                {
                    filePath = r.FilePath,
                    relativePath = Path.GetRelativePath(currentWorkspace, r.FilePath),
                    line = r.Line,
                    column = r.Column,
                    text = r.Text.Trim()
                }).ToArray();
            }

            case "search/replaceAll":
            {
                if (string.IsNullOrWhiteSpace(currentWorkspace) || !Directory.Exists(currentWorkspace))
                    return new { files = 0, occurrences = 0 };
                var query = p["query"]?.GetValue<string>() ?? string.Empty;
                var replacement = p["replacement"]?.GetValue<string>() ?? string.Empty;
                if (string.IsNullOrEmpty(query)) return new { files = 0, occurrences = 0 };
                var caseSensitive = p["caseSensitive"]?.GetValue<bool>() ?? false;
                var regex = p["regex"]?.GetValue<bool>() ?? false;
                var results = searchService.ReplaceAll(currentWorkspace, query, replacement, caseSensitive, regex, 500);
                return new { files = results.Count, occurrences = results.Sum(r => r.Occurrences) };
            }

            case "git/status":
                return await GetGitStatusAsync();

            case "git/diff":
                return await GetGitDiffContentsAsync(p["path"]?.GetValue<string>());

            case "git/stage":
                if (gitService is null) return new { ok = false };
                await gitService.StageAsync([p["path"]?.GetValue<string>() ?? "."]);
                return await GetGitStatusAsync();

            case "git/unstage":
                if (gitService is null) return new { ok = false };
                await gitService.UnstageAsync([p["path"]?.GetValue<string>() ?? "."]);
                return await GetGitStatusAsync();

            case "git/commit":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                var msg = p["message"]?.GetValue<string>() ?? string.Empty;
                await gitService.CommitAsync(msg);
                return await GetGitStatusAsync();

            case "git/pull":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.PullAsync();
                return await GetGitStatusAsync();

            case "git/push":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.PushAsync();
                return await GetGitStatusAsync();

            case "git/history":
                if (gitService is null) return Array.Empty<object>();
                var history = await gitService.GetHistoryAsync(40);
                return history.Select(h => new { hash = h.Hash[..Math.Min(7, h.Hash.Length)], author = h.Author, date = h.Date.ToString("yyyy-MM-dd HH:mm"), subject = h.Subject }).ToArray();

            case "github/status":
            {
                var available = await gitHubAccountService.IsAvailableAsync();
                IReadOnlyList<GitHubAccount> accounts = [];
                string? error = null;
                if (available)
                {
                    try { accounts = await gitHubAccountService.ListAccountsAsync(); }
                    catch (InvalidOperationException ex) { error = ex.Message; }
                }
                return new { available, accounts = accounts.Select(a => a.Login).ToArray(), credentialStore = gitHubAccountService.CredentialStore, error };
            }

            case "github/login":
            {
                if (!await gitHubAccountService.IsAvailableAsync())
                    throw new InvalidOperationException("Git Credential Manager est indisponible. Installez ou mettez à jour Git for Windows.");
                await gitHubAccountService.LoginAsync();
                try
                {
                    var refreshed = await gitHubAccountService.ListAccountsAsync();
                    return new { accounts = refreshed.Select(a => a.Login).ToArray(), error = (string?)null };
                }
                catch (InvalidOperationException ex)
                {
                    return new { accounts = Array.Empty<string>(), error = "Git Credential Manager n’a pas pu relire le compte après la connexion : " + ex.Message };
                }
            }

            case "github/logout":
            {
                var login = p["login"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(login))
                    await gitHubAccountService.LogoutAsync(login);
                else
                    await gitHubAccountService.RevokeAllAsync();
                var remaining = await gitHubAccountService.ListAccountsAsync();
                return new { accounts = remaining.Select(a => a.Login).ToArray() };
            }

            case "run/file":
            {
                var path = p["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Aucun fichier actif à exécuter.");
                if (IsDotnetTarget(path))
                {
                    var res = await compilerService.RunAsync(path);
                    return new { success = res.Success, exitCode = res.ExitCode, diagnostics = res.Diagnostics };
                }
                return await RunLanguageAsync(path, compileOnly: false);
            }

            case "run/project":
            {
                var path = p["path"]?.GetValue<string>() ?? currentWorkspace
                    ?? throw new InvalidOperationException("Ouvrez un dossier de projet avant de le lancer.");
                var project = compilerService.ResolveRunnableProject(path)
                    ?? throw new InvalidOperationException("Aucune application de démarrage trouvée. Les projets de test ne se lancent pas avec F5; utilisez la commande « Lancer les tests du projet ».");
                var workingDirectory = currentWorkspace ?? (Directory.Exists(path)
                    ? Path.GetFullPath(path)
                    : Path.GetDirectoryName(Path.GetFullPath(path))!);
                terminalService.SetWorkingDirectory(workingDirectory);
                var command = $"dotnet run --project \"{project}\"";
                var exitCode = await terminalService.ExecuteAsync(command);
                return new { success = exitCode == 0, exitCode, project };
            }

            case "run/build":
            {
                var path = p["path"]?.GetValue<string>() ?? currentWorkspace ?? throw new InvalidOperationException("Aucun projet à compiler.");
                if (IsDotnetTarget(path))
                {
                    var res = await compilerService.BuildAsync(path);
                    return new { success = res.Success, exitCode = res.ExitCode, diagnostics = res.Diagnostics };
                }
                return await RunLanguageAsync(path, compileOnly: true);
            }

            case "run/stop":
                compilerService.Stop();
                scriptRunnerService.Stop();
                return new { stopped = true };

            case "terminal/exec":
            {
                if (examPolicyService.IsFeatureBlocked("terminal", settings.ExamMode))
                    throw new InvalidOperationException("Le terminal est bloqué en Mode Examen.");
                var cmd = p["command"]?.GetValue<string>() ?? string.Empty;
                var code = await terminalService.ExecuteAsync(cmd);
                return new { exitCode = code, workingDirectory = terminalService.WorkingDirectory };
            }

            case "terminal/sendInput":
                if (examPolicyService.IsFeatureBlocked("terminal", settings.ExamMode))
                    throw new InvalidOperationException("Le terminal est bloqué en Mode Examen.");
                terminalService.SendInput(p["text"]?.GetValue<string>() ?? string.Empty);
                return new { ok = true };

            case "terminal/stop":
                if (examPolicyService.IsFeatureBlocked("terminal", settings.ExamMode))
                    throw new InvalidOperationException("Le terminal est bloqué en Mode Examen.");
                terminalService.Stop();
                return new { ok = true };

            case "terminal/setProfile":
                if (examPolicyService.IsFeatureBlocked("terminal", settings.ExamMode))
                    throw new InvalidOperationException("Le terminal est bloqué en Mode Examen.");
                terminalService.SetShellProfile(p["profile"]?.GetValue<string>() ?? "PowerShell");
                return new { profile = terminalService.ShellProfile, backend = terminalService.BackendName };

            case "terminal/status":
                return new
                {
                    isRunning = terminalService.IsRunning,
                    profile = terminalService.ShellProfile,
                    backend = terminalService.BackendName,
                    workingDirectory = terminalService.WorkingDirectory
                };

            case "ai/chat":
                return await HandleAiChatAsync(p);

            case "exam/toggle":
                settings.ExamMode = !settings.ExamMode;
                settingsService.Save(settings);
                examPolicyService.RecordEvent(settings.ExamMode ? "EXAM_MODE_ENABLED" : "EXAM_MODE_DISABLED", "Via WebWorkbench");
                return new { examMode = settings.ExamMode };

            case "learning/toggle":
                settings.LearningMode = !settings.LearningMode;
                settingsService.Save(settings);
                return new { learningMode = settings.LearningMode };

            case "learning/getHint":
                return new { hint = learningHintService.GetHint(p["code"]?.GetValue<string>() ?? string.Empty) };

            case "extensions/list":
            {
                if (examPolicyService.IsFeatureBlocked("extensions", settings.ExamMode))
                    return new { blocked = true, items = Array.Empty<object>() };
                var list = extensionService.Load(currentWorkspace);
                return new
                {
                    blocked = false,
                    items = list.Select(e => new
                    {
                        id = e.Id ?? "ext",
                        name = e.Name ?? e.Id ?? "Extension",
                        version = e.Version ?? "1.0.0",
                        permissions = e.Permissions,
                        loaded = e.Loaded,
                        error = e.Error
                    }).ToArray()
                };
            }

            // ==================== ANALYSE DE CODE ====================
            case "code/symbols":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var symbols = codeSymbolService.GetSymbols(source);
                return symbols.Select(s => new { s.Name, s.Kind, s.Line, s.Column }).ToArray();
            }

            case "code/references":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var offset = p["offset"]?.GetValue<int>() ?? 0;
                var refs = codeReferenceService.FindReferences(source, offset);
                return refs.Select(r => new { r.Name, r.Offset, r.Length, r.Line, r.Column }).ToArray();
            }

            case "code/rename":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var offset = p["offset"]?.GetValue<int>() ?? 0;
                var newName = p["newName"]?.GetValue<string>() ?? string.Empty;
                var result = codeRenameService.Rename(source, offset, newName);
                return result is null ? null : new { result.Text, result.OldName, result.NewName, result.Occurrences };
            }

            case "code/format":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var ext = p["extension"]?.GetValue<string>() ?? ".txt";
                var formatted = ext.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                    ? formatService.FormatCSharp(source, settings.TabSize)
                    : source;
                return new { text = formatted };
            }

            case "code/complete":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var offset = p["offset"]?.GetValue<int>() ?? 0;
                var ext = p["extension"]?.GetValue<string>();
                var items = autoCompleteService.GetCompletionItems(source, offset, ext);
                return items.Select(i => new { i.DisplayText, i.InsertText, i.Kind }).ToArray();
            }

            case "code/liveAnalyze":
            {
                var source = p["source"]?.GetValue<string>() ?? string.Empty;
                var ext = p["extension"]?.GetValue<string>() ?? ".cs";
                if (!ext.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                    return Array.Empty<object>();
                var diags = await liveDiagnosticsCoordinator.AnalyzeAsync(
                    source,
                    code => codeAnalysisService.Analyze(code),
                    TimeSpan.FromMilliseconds(200),
                    CancellationToken.None);
                if (diags is null) return Array.Empty<object>();
                return diags.Select(d => new { d.Severity, d.Message, d.Line, d.Column, d.Code, d.EndLine, d.EndColumn }).ToArray();
            }

            case "file/saveFormatted":
            {
                var path = p["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Chemin manquant.");
                var content = p["content"]?.GetValue<string>() ?? string.Empty;
                var result = documentPersistenceService.Save(path, content, settings.FormatOnSave, settings.TabSize);
                return new { saved = true, path, name = Path.GetFileName(path), content = result.Content, wasFormatted = result.WasFormatted };
            }

            // ==================== DÉBOGAGE ====================
            case "debug/start":
            {
                if (examPolicyService.IsFeatureBlocked("debug", settings.ExamMode))
                    throw new InvalidOperationException("Le débogage est bloqué en Mode Examen.");
                var programPath = p["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Chemin du programme manquant.");
                var adapterPath = debuggerService.FindAdapter();
                if (adapterPath is null) throw new InvalidOperationException("Adaptateur de débogage (vsdbg) introuvable. Installez Visual Studio ou .NET vsdbg.");
                debuggerService.PreferredAdapterPath = settings.DebuggerPath ?? adapterPath;

                var breakpointsJson = p["breakpoints"] as JsonArray ?? [];
                var breakpoints = breakpointsJson
                    .OfType<JsonObject>()
                    .Select(b => new DebugBreakpoint(b["filePath"]?.GetValue<string>() ?? "", b["line"]?.GetValue<int>() ?? 0))
                    .ToArray();

                var workDir = Path.GetDirectoryName(programPath) ?? currentWorkspace ?? Environment.CurrentDirectory;
                await debuggerService.StartAsync(programPath, workDir, breakpoints);
                return new { started = true, adapterPath };
            }

            case "debug/continue":
                await debuggerService.ContinueAsync();
                return new { ok = true };

            case "debug/stepOver":
                await debuggerService.StepOverAsync();
                return new { ok = true };

            case "debug/stepInto":
                await debuggerService.StepIntoAsync();
                return new { ok = true };

            case "debug/stepOut":
                await debuggerService.StepOutAsync();
                return new { ok = true };

            case "debug/stop":
                await debuggerService.DisposeAsync();
                return new { stopped = true };

            case "debug/status":
                return new { isRunning = debuggerService.IsRunning, lastError = debuggerService.LastError };

            // ==================== TESTS ====================
            case "tests/run":
            {
                var path = p["path"]?.GetValue<string>() ?? currentWorkspace ?? throw new InvalidOperationException("Aucun projet de tests spécifié.");
                var target = testService.ResolveTestProject(path);
                var result = await testService.RunAsync(target);
                EmitEvent("output/append", new { text = result.Output, kind = "Output" });
                return new
                {
                    passed = result.Passed,
                    failed = result.Failed,
                    skipped = result.Skipped,
                    total = result.Passed + result.Failed + result.Skipped,
                    success = result.Success,
                    output = result.Output
                };
            }

            // ==================== WORKSPACE TASKS ====================
            case "tasks/list":
            {
                if (string.IsNullOrWhiteSpace(currentWorkspace)) return Array.Empty<object>();
                var tasks = workspaceTaskService.Load(currentWorkspace);
                return tasks.Select(t => new { id = t.Name, label = t.Name, t.Command, workingDirectory = t.WorkingDirectory }).ToArray();
            }

            case "tasks/run":
            {
                var taskName = p["id"]?.GetValue<string>() ?? p["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom de tâche manquant.");
                if (string.IsNullOrWhiteSpace(currentWorkspace)) throw new InvalidOperationException("Aucun workspace ouvert.");
                var tasks = workspaceTaskService.Load(currentWorkspace);
                var task = tasks.FirstOrDefault(t => string.Equals(t.Name, taskName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"Tâche '{taskName}' introuvable.");
                var result = await workspaceTaskService.RunAsync(currentWorkspace, task.Name);
                EmitEvent("output/append", new { text = result.Output, kind = "Output" });
                return new { success = result.Success, exitCode = result.ExitCode, output = result.Output };
            }

            // ==================== WORKSPACE PROFILES ====================
            case "profiles/list":
            {
                if (string.IsNullOrWhiteSpace(currentWorkspace)) return Array.Empty<object>();
                var profiles = workspaceProfileService.Load(currentWorkspace);
                var active = workspaceProfileService.GetActiveName(currentWorkspace);
                return new
                {
                    active,
                    profiles = profiles.Select(pr => new
                    {
                        pr.Name,
                        pr.BuildCommand,
                        pr.RunCommand,
                        pr.TestCommand,
                        isActive = pr.Name == active
                    }).ToArray()
                };
            }

            case "profiles/setActive":
            {
                var name = p["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom de profil manquant.");
                if (string.IsNullOrWhiteSpace(currentWorkspace)) throw new InvalidOperationException("Aucun workspace ouvert.");
                workspaceProfileService.SetActive(currentWorkspace, name);
                return new { active = name };
            }

            // ==================== OUTIL REGISTRY ====================
            case "tools/list":
            {
                var all = toolRegistryService.InspectAll();
                return all.Select(x => new
                {
                    id = x.Provider.Id,
                    name = x.Provider.DisplayName,
                    isAvailable = x.Status.IsAvailable,
                    version = x.Status.Version,
                    resolvedPath = x.Status.ResolvedPath,
                    message = x.Status.Message
                }).ToArray();
            }

            // ==================== AI AGENT ====================
            case "ai/generatePlan":
            {
                if (examPolicyService.IsFeatureBlocked("ai", settings.ExamMode))
                    throw new InvalidOperationException("L'assistant IA est bloqué en Mode Examen.");
                if (string.IsNullOrWhiteSpace(currentWorkspace)) throw new InvalidOperationException("Aucun workspace ouvert.");
                var prompt = p["prompt"]?.GetValue<string>() ?? throw new InvalidOperationException("Description de tâche manquante.");

                if (aiAgentService is null)
                {
                    var router = AiProviderFactory.Create(settings, secretStore);
                    aiAgentService = new AiAgentService(router: router);
                }

                var changes = await aiAgentService.GeneratePlanAsync(settings.OllamaEndpoint, settings.OllamaModel, currentWorkspace, prompt);
                lastGeneratedPlan = changes;
                return new
                {
                    count = changes.Count,
                    changes = changes.Select(c => new { c.RelativePath, preview = c.Content.Length > 3_000 ? c.Content[..3_000] + "\n… (aperçu tronqué)" : c.Content }).ToArray()
                };
            }

            case "ai/applyPlan":
            {
                if (aiAgentService is null || string.IsNullOrWhiteSpace(currentWorkspace) || lastGeneratedPlan is null)
                    throw new InvalidOperationException("Aucun plan à appliquer.");
                await aiAgentService.ApplyPlanAsync(currentWorkspace, lastGeneratedPlan);
                await refreshTree_Internal();
                return new { applied = true };
            }

            case "ai/restorePlan":
            {
                if (aiAgentService is null || string.IsNullOrWhiteSpace(currentWorkspace))
                    throw new InvalidOperationException("Aucun historique de plan disponible.");
                await aiAgentService.RestoreLastPlanAsync(currentWorkspace);
                await refreshTree_Internal();
                return new { restored = true };
            }

            case "ai/getConfig":
            {
                return new
                {
                    ollamaEndpoint = settings.OllamaEndpoint,
                    ollamaModel = settings.OllamaModel,
                    aiProviderPreference = settings.AiProviderPreference,
                    geminiModel = settings.GeminiModel,
                    groqModel = settings.GroqModel,
                    hasGemini1 = !string.IsNullOrWhiteSpace(secretStore.Get(AiProviderFactory.GeminiKey1)),
                    hasGemini2 = !string.IsNullOrWhiteSpace(secretStore.Get(AiProviderFactory.GeminiKey2)),
                    hasGroq1 = !string.IsNullOrWhiteSpace(secretStore.Get(AiProviderFactory.GroqKey1)),
                    hasGroq2 = !string.IsNullOrWhiteSpace(secretStore.Get(AiProviderFactory.GroqKey2))
                };
            }

            case "ai/saveConfig":
            {
                if (p["ollamaEndpoint"] is not null) settings.OllamaEndpoint = p["ollamaEndpoint"]!.GetValue<string>();
                if (p["ollamaModel"] is not null) settings.OllamaModel = p["ollamaModel"]!.GetValue<string>();
                if (p["aiProviderPreference"] is not null) settings.AiProviderPreference = p["aiProviderPreference"]!.GetValue<string>();
                if (p["geminiModel"] is not null) settings.GeminiModel = p["geminiModel"]!.GetValue<string>();
                if (p["groqModel"] is not null) settings.GroqModel = p["groqModel"]!.GetValue<string>();

                void SaveKey(string paramKey, string secretKey)
                {
                    var v = p[paramKey]?.GetValue<string>();
                    if (v is null) return;
                    if (string.IsNullOrWhiteSpace(v)) secretStore.Delete(secretKey);
                    else secretStore.Set(secretKey, v.Trim());
                }
                SaveKey("geminiKey1", AiProviderFactory.GeminiKey1);
                SaveKey("geminiKey2", AiProviderFactory.GeminiKey2);
                SaveKey("groqKey1", AiProviderFactory.GroqKey1);
                SaveKey("groqKey2", AiProviderFactory.GroqKey2);
                settingsService.Save(settings);
                aiAgentService = null;
                return new { saved = true };
            }

            // ==================== PROJET C#, PREVIEW, GIT AVANCÉ, EXTENSIONS ====================
            case "workspace/newCSharpProject":
            {
                var parent = windowAction("dialog/pickFolder") as string;
                if (string.IsNullOrWhiteSpace(parent)) return new { cancelled = true };
                var name = p["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom de projet manquant.");
                var createdRoot = projectService.CreateCSharpProject(parent, name);
                return OpenFolder(createdRoot);
            }

            case "workspace/clearRecent":
            {
                settings.RecentProjects.Clear();
                settingsService.Save(settings);
                return new { cleared = true };
            }

            case "run/sendInput":
            {
                var text = p["text"]?.GetValue<string>() ?? string.Empty;
                compilerService.SendInput(text);
                return new { sent = true };
            }

            case "preview/render":
            {
                var path = p["path"]?.GetValue<string>() ?? "apercu.md";
                var content = p["content"]?.GetValue<string>() ?? string.Empty;
                var ext = Path.GetExtension(path);
                if (!previewService.CanPreview(ext))
                    throw new InvalidOperationException("L'aperçu est disponible pour les fichiers HTML, CSS et Markdown.");
                var htmlPath = previewService.CreatePreviewFile(path, content);
                return new { html = File.ReadAllText(htmlPath), previewPath = htmlPath };
            }

            case "extensions/openFolder":
            {
                Directory.CreateDirectory(extensionService.ExtensionsDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{extensionService.ExtensionsDirectory}\"") { UseShellExecute = true });
                return new { opened = true, path = extensionService.ExtensionsDirectory };
            }

            case "git/fetch":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.FetchAsync();
                return await GetGitStatusAsync();

            case "git/stash":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.StashPushAsync(p["message"]?.GetValue<string>());
                return await GetGitStatusAsync();

            case "git/stashPop":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.StashPopAsync();
                return await GetGitStatusAsync();

            case "git/branches":
            {
                if (gitService is null) return Array.Empty<object>();
                var branches = await gitService.GetBranchesAsync();
                return branches.Select(b => new { b.Name, b.IsCurrent }).ToArray();
            }

            case "git/createBranch":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.CreateBranchAsync(p["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom de branche manquant."));
                return await GetGitStatusAsync();

            case "git/checkout":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.CheckoutAsync(p["name"]?.GetValue<string>() ?? throw new InvalidOperationException("Nom de branche manquant."));
                return await GetGitStatusAsync();

            case "git/merge":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.MergeAsync(p["branch"]?.GetValue<string>() ?? throw new InvalidOperationException("Branche manquante."));
                return await GetGitStatusAsync();

            case "git/rebase":
                if (gitService is null) throw new InvalidOperationException("Aucun dépôt Git ouvert.");
                await gitService.RebaseAsync(p["branch"]?.GetValue<string>() ?? throw new InvalidOperationException("Branche manquante."));
                return await GetGitStatusAsync();

            case "git/diffAll":
            {
                if (gitService is null) return new { diff = "" };
                var staged = p["staged"]?.GetValue<bool>() ?? false;
                var diff = await gitService.GetDiffAsync(null, staged);
                return new { diff };
            }

            default:
                throw new NotSupportedException($"Méthode inconnue : {method}");
        }
    }

    private async Task<object> InitializeAsync()
    {
        if (!string.IsNullOrWhiteSpace(settings.LastWorkspace) && Directory.Exists(settings.LastWorkspace))
        {
            currentWorkspace = settings.LastWorkspace;
            gitService = new GitService(currentWorkspace, () => gitHubAccountService.CredentialStore);
            terminalService.SetWorkingDirectory(currentWorkspace);
        }

        IReadOnlyList<GitHubAccount> accounts = [];
        try { accounts = await gitHubAccountService.ListAccountsAsync(); } catch { }

        return new
        {
            settings = new
            {
                theme = settings.Theme,
                editorFontSize = settings.EditorFontSize,
                wordWrap = settings.WordWrap,
                tabSize = settings.TabSize,
                autoSave = settings.AutoSave,
                autoSaveDelaySeconds = settings.AutoSaveDelaySeconds,
                formatOnSave = settings.FormatOnSave,
                openFiles = settings.OpenFiles.Where(File.Exists).Take(30).ToArray(),
                examMode = settings.ExamMode,
                learningMode = settings.LearningMode,
                showWelcomeOnStartup = settings.ShowWelcomeOnStartup,
                ollamaModel = settings.OllamaModel,
                ollamaEndpoint = settings.OllamaEndpoint,
                aiProviderPreference = settings.AiProviderPreference,
                workbenchSidebarVisible = settings.WorkbenchSidebarVisible,
                workbenchPanelVisible = settings.WorkbenchPanelVisible,
                activeActivity = settings.ActiveActivity
            },
            workspace = currentWorkspace,
            workspaceName = currentWorkspace is null ? null : Path.GetFileName(currentWorkspace),
            recentProjects = settings.RecentProjects.Where(Directory.Exists).Take(10).ToArray(),
            gitHubAccounts = accounts.Select(a => a.Login).ToArray(),
            terminalBackend = terminalService.BackendName,
            terminalProfile = terminalService.ShellProfile,
            terminalCwd = terminalService.WorkingDirectory
        };
    }

    private object UpdateSettings(JsonObject p)
    {
        if (p["theme"] is not null) settings.Theme = p["theme"]!.GetValue<string>();
        if (p["wordWrap"] is not null) settings.WordWrap = p["wordWrap"]!.GetValue<bool>();
        if (p["autoSave"] is not null) settings.AutoSave = p["autoSave"]!.GetValue<bool>();
        if (p["autoSaveDelaySeconds"] is not null) settings.AutoSaveDelaySeconds = Math.Clamp(p["autoSaveDelaySeconds"]!.GetValue<int>(), 10, 3600);
        if (p["formatOnSave"] is not null) settings.FormatOnSave = p["formatOnSave"]!.GetValue<bool>();
        if (p["showWelcomeOnStartup"] is not null) settings.ShowWelcomeOnStartup = p["showWelcomeOnStartup"]!.GetValue<bool>();
        if (p["workbenchSidebarVisible"] is not null) settings.WorkbenchSidebarVisible = p["workbenchSidebarVisible"]!.GetValue<bool>();
        if (p["workbenchPanelVisible"] is not null) settings.WorkbenchPanelVisible = p["workbenchPanelVisible"]!.GetValue<bool>();
        if (p["activeActivity"] is not null) settings.ActiveActivity = p["activeActivity"]!.GetValue<string>();
        if (p["editorFontSize"] is not null) settings.EditorFontSize = p["editorFontSize"]!.GetValue<double>();
        if (p["tabSize"] is not null) settings.TabSize = p["tabSize"]!.GetValue<int>();
        if (p["openFiles"] is JsonArray openFiles)
        {
            settings.OpenFiles = openFiles
                .OfType<JsonValue>()
                .Select(value => value.TryGetValue<string>(out var file) ? file : null)
                .Where(file => !string.IsNullOrWhiteSpace(file) && File.Exists(file))
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(30)
                .ToList();
        }
        settingsService.Save(settings);
        return new { saved = true };
    }

    private static bool IsDotnetTarget(string path)
    {
        if (Directory.Exists(path)) return true;
        var extension = Path.GetExtension(path);
        return extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".sln", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<object> RunLanguageAsync(string path, bool compileOnly)
    {
        var command = compileOnly ? languageRunner.ResolveCompile(path) : languageRunner.Resolve(path);
        if (command is null)
            throw new InvalidOperationException(compileOnly
                ? $"La compilation séparée n’est pas requise pour {Path.GetExtension(path)}. Utilisez Exécuter."
                : $"Aucun exécuteur configuré pour {Path.GetExtension(path)}.");

        var missing = languageRunner.CheckTools(command).Where(tool => !tool.IsAvailable).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException("Outil(s) manquant(s) : " + string.Join(" ; ", missing.Select(tool => tool.Message)));

        var exitCode = await scriptRunnerService.RunAsync(command, Path.GetDirectoryName(path) ?? currentWorkspace ?? Environment.CurrentDirectory);
        return new { success = exitCode == 0, exitCode, diagnostics = Array.Empty<object>(), language = command.Language };
    }

    private object? OpenFolder(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return null;

        currentWorkspace = Path.GetFullPath(folderPath);
        gitService = new GitService(currentWorkspace, () => gitHubAccountService.CredentialStore);
        terminalService.SetWorkingDirectory(currentWorkspace);

        settings.LastWorkspace = currentWorkspace;
        settings.RecentProjects.RemoveAll(r => string.Equals(r, currentWorkspace, StringComparison.OrdinalIgnoreCase));
        settings.RecentProjects.Insert(0, currentWorkspace);
        if (settings.RecentProjects.Count > 12) settings.RecentProjects.RemoveRange(12, settings.RecentProjects.Count - 12);
        settingsService.Save(settings);

        return new
        {
            workspace = currentWorkspace,
            workspaceName = Path.GetFileName(currentWorkspace),
            tree = ListDirectoryTree(currentWorkspace)
        };
    }

    private object? ReadFileResponse(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var content = fileService.ReadText(path);
        var readOnly = fileService.IsReadOnly(path);
        return new
        {
            path = Path.GetFullPath(path),
            name = Path.GetFileName(path),
            content,
            readOnly
        };
    }

    private object[] ListDirectoryTree(string? root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return [];

        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "bin", "obj", "node_modules", ".vs" };
        var items = new List<object>();

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(root).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(dir);
                if (ignored.Contains(name)) continue;
                items.Add(new { name, path = dir, isDirectory = true });
            }

            foreach (var file in Directory.EnumerateFiles(root).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                items.Add(new { name = Path.GetFileName(file), path = file, isDirectory = false });
            }
        }
        catch { }

        return [.. items];
    }

    private async Task<object> GetGitStatusAsync()
    {
        if (gitService is null) return new { isRepo = false, branch = "", files = Array.Empty<object>() };
        try
        {
            var status = await gitService.GetStatusAsync();
            return new
            {
                isRepo = true,
                branch = status.Branch,
                files = status.Files.Select(f => new
                {
                    path = f.Path,
                    indexStatus = f.IndexStatus,
                    workTreeStatus = f.WorkTreeStatus,
                    staged = !string.IsNullOrWhiteSpace(f.IndexStatus) && f.IndexStatus != "?"
                }).ToArray()
            };
        }
        catch
        {
            return new { isRepo = false, branch = "", files = Array.Empty<object>() };
        }
    }

    private async Task<object> GetGitDiffContentsAsync(string? relativePath)
    {
        if (currentWorkspace is null || string.IsNullOrWhiteSpace(relativePath))
            return new { original = "", modified = "", path = relativePath ?? "" };

        var fullPath = Path.Combine(currentWorkspace, relativePath);
        var modified = File.Exists(fullPath) ? fileService.ReadText(fullPath) : string.Empty;
        var original = string.Empty;

        try
        {
            var psi = new ProcessStartInfo("git", $"show HEAD:\"{relativePath.Replace('\\', '/')}\"")
            {
                WorkingDirectory = currentWorkspace,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is not null)
            {
                original = await proc.StandardOutput.ReadToEndAsync();
                await proc.WaitForExitAsync();
                if (proc.ExitCode != 0) original = string.Empty;
            }
        }
        catch { }

        return new { original, modified, path = fullPath, name = Path.GetFileName(relativePath) };
    }

    private async Task<object> HandleAiChatAsync(JsonObject p)
    {
        if (examPolicyService.IsFeatureBlocked("ai", settings.ExamMode))
            throw new InvalidOperationException("L'assistant IA est bloqué en Mode Examen.");

        var prompt = p["prompt"]?.GetValue<string>() ?? string.Empty;
        var activeFile = p["activeFile"]?.GetValue<string>();
        var activeContent = p["activeContent"]?.GetValue<string>();

        var messages = new List<(string Role, string Content)>
        {
            ("system", "Tu es l'assistant IA de KEYCE CODE, un éditeur de code pédagogique. Réponds en français de manière claire, concise et précise.")
        };

        if (p["history"] is JsonArray history)
        {
            foreach (var entry in history.OfType<JsonObject>().TakeLast(20))
            {
                var role = entry["role"]?.GetValue<string>();
                var content = entry["content"]?.GetValue<string>();
                if (role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(content)) continue;
                messages.Add((role, content.Length > 8_000 ? content[..8_000] : content));
            }
        }

        if (!string.IsNullOrWhiteSpace(activeFile) && !string.IsNullOrWhiteSpace(activeContent))
        {
            var snippet = activeContent.Length > 4000 ? activeContent[..4000] : activeContent;
            messages.Add(("user", $"Contexte du fichier actif ({Path.GetFileName(activeFile)}):\n```\n{snippet}\n```\n\nQuestion: {prompt}"));
        }
        else
        {
            messages.Add(("user", prompt));
        }

        AiRouterService? router = null;
        string? cloudFailure = null;
        if (settings.AiProviderPreference != "Ollama")
        {
            try { router = AiProviderFactory.Create(settings, secretStore); }
            catch (Win32Exception ex) { cloudFailure = ex.Message; }
        }

        if (router?.ProviderNames.Count > 0)
        {
            try
            {
                var result = await router.ChatAsync(messages);
                return new { provider = result.Provider, model = result.Model, content = result.Content };
            }
            catch (InvalidOperationException ex) { cloudFailure = ex.Message; }
        }

        if (settings.AiProviderPreference == "Cloud")
            throw new InvalidOperationException(cloudFailure ?? "Aucune clé Gemini ou Groq n’est enregistrée. Ajoute une clé dans la configuration IA.");

        try
        {
            var content = await new OllamaChatService().ChatAsync(settings.OllamaEndpoint, settings.OllamaModel, messages);
            return new { provider = "Ollama local", model = settings.OllamaModel, content };
        }
        catch (Exception ex) when (cloudFailure is not null && ex is not OperationCanceledException)
        {
            throw new InvalidOperationException($"Les fournisseurs cloud ne sont pas disponibles ({cloudFailure}) et Ollama n’a pas répondu ({ex.Message}). Vérifie les clés dans la configuration IA ou le démarrage d’Ollama.", ex);
        }
    }

    private Task<object[]> refreshTree_Internal()
    {
        return Task.FromResult(ListDirectoryTree(currentWorkspace));
    }

    public void Dispose()
    {
        terminalService.Dispose();
        liveDiagnosticsCoordinator.Dispose();
        debuggerService.DisposeAsync().AsTask().Wait(2000);
    }
}
