using KeyceCode.Models;
using KeyceCode.Services;

namespace KeyceCode.ViewModels;

/// <summary>Terminal intégré : saisie de commandes, historique (↑/↓), programmes interactifs.</summary>
public sealed class TerminalViewModel : ViewModelBase
{
    private readonly TerminalService _terminal;
    private readonly WorkspaceTaskService _taskService = new();
    private readonly List<string> _history = new();
    private int _historyIndex;
    private string _inputText = "";
    private string _shellProfile = "cmd";
    private bool _isBusy;
    private bool _isTaskBusy;
    private CancellationTokenSource? _taskCancellation;
    private string? _workspacePath;
    private IReadOnlyList<WorkspaceTask> _tasks = [];
    private WorkspaceTask? _selectedTask;

    public event Action<BuildDiagnostic>? DiagnosticActivated;

    public void ActivateDiagnostic(BuildDiagnostic diagnostic) => DiagnosticActivated?.Invoke(diagnostic);

    public TerminalViewModel(string? initialDirectory = null)
    {
        _terminal = new TerminalService(initialDirectory);
        _terminal.OutputReceived += (text, kind) => PostToUi(() => Log.Append(text, kind));
        _terminal.DirectoryChanged += () => PostToUi(() => OnPropertyChanged(nameof(Prompt)));
        _terminal.ClearRequested += () => PostToUi(Log.Clear);

        SubmitCommand = new RelayCommand(Submit);
        StopCommand = new RelayCommand(Stop, () => IsBusy);
        ClearCommand = new RelayCommand(Log.Clear);
        HistoryUpCommand = new RelayCommand(HistoryUp);
        HistoryDownCommand = new RelayCommand(HistoryDown);
        RunTaskCommand = new RelayCommand(() => _ = RunTaskAsync(), () => SelectedTask is not null && !IsTaskBusy);

        Log.AppendLine("Terminal KEYCE CODE — tapez une commande (ex. dotnet --version).", OutputKind.Info);
    }

    public ConsoleBuffer Log { get; } = new();

    public RelayCommand SubmitCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand HistoryUpCommand { get; }
    public RelayCommand HistoryDownCommand { get; }
    public RelayCommand RunTaskCommand { get; }

    public IReadOnlyList<WorkspaceTask> Tasks
    {
        get => _tasks;
        private set => SetProperty(ref _tasks, value);
    }

    public WorkspaceTask? SelectedTask
    {
        get => _selectedTask;
        set { if (SetProperty(ref _selectedTask, value)) RelayCommand.Refresh(); }
    }

    public bool IsTaskBusy
    {
        get => _isTaskBusy;
        private set { if (SetProperty(ref _isTaskBusy, value)) RelayCommand.Refresh(); }
    }

    public IReadOnlyList<string> ShellProfiles => _terminal.ShellProfiles;

    public string ShellProfile
    {
        get => _shellProfile;
        set
        {
            var profile = value.Equals("PowerShell", StringComparison.OrdinalIgnoreCase) ? "PowerShell" : "cmd";
            if (!SetProperty(ref _shellProfile, profile)) return;
            _terminal.SetShellProfile(profile);
            OnPropertyChanged(nameof(Prompt));
        }
    }

    /// <summary>Texte affiché avant la zone de saisie : dossier courant, ou "›" si un programme attend une saisie.</summary>
    public string Prompt => IsBusy ? "›" : (ShellProfile == "PowerShell" ? "PS " : "") + _terminal.WorkingDirectory + ">";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(Prompt));
            RelayCommand.Refresh();
        }
    }

    public string InputText
    {
        get => _inputText;
        set => SetProperty(ref _inputText, value);
    }

    /// <summary>Place le terminal dans le dossier du projet ouvert.</summary>
    public void SetWorkingDirectory(string path)
    {
        _terminal.SetWorkingDirectory(path);
        _workspacePath = Directory.Exists(path) ? Path.GetFullPath(path) : null;
        RefreshTasks();
    }

    public void RefreshTasks()
    {
        if (string.IsNullOrWhiteSpace(_workspacePath)) { Tasks = []; SelectedTask = null; return; }
        try
        {
            Tasks = _taskService.Load(_workspacePath);
            SelectedTask = Tasks.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Tasks = []; SelectedTask = null;
            Log.AppendLine("Tâches workspace : " + ex.Message, OutputKind.Error);
        }
    }

    /// <summary>Arrête la commande en cours (à appeler aussi à la fermeture de l'application).</summary>
    public void Stop()
    {
        if (IsTaskBusy)
        {
            _taskCancellation?.Cancel();
            return;
        }

        if (IsBusy) _terminal.Stop();
    }

    private void Submit()
    {
        string text = InputText;
        InputText = "";

        // Un programme tourne : ce que l'utilisateur tape est sa saisie clavier.
        if (IsBusy)
        {
            Log.AppendInput(text);
            _terminal.SendInput(text);
            return;
        }

        if (string.IsNullOrWhiteSpace(text)) return;

        _history.Add(text);
        _historyIndex = _history.Count;
        Log.AppendLine($"{_terminal.WorkingDirectory}> {text}", OutputKind.Input);
        _ = ExecuteAsync(text);
    }

    private async Task ExecuteAsync(string text)
    {
        IsBusy = true;
        try
        {
            int code = await _terminal.ExecuteAsync(text);
            if (code != 0) Log.AppendLine($"(code de sortie : {code})", OutputKind.Info);
        }
        catch (Exception ex)
        {
            Log.AppendLine(ex.Message, OutputKind.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RunTaskAsync()
    {
        if (SelectedTask is null || string.IsNullOrWhiteSpace(_workspacePath)) return;
        IsTaskBusy = true;
        using var cancellation = new CancellationTokenSource();
        _taskCancellation = cancellation;
        try
        {
            Log.AppendLine($"> tâche {SelectedTask.Name}", OutputKind.Input);
            var result = await _taskService.RunAsync(_workspacePath, SelectedTask.Name, cancellation.Token);
            if (!string.IsNullOrEmpty(result.Output)) Log.Append(result.Output, result.Success ? OutputKind.StdOut : OutputKind.StdErr);
            foreach (var diagnostic in result.Diagnostics)
                Log.AppendDiagnostic(diagnostic);
            Log.AppendLine($"Tâche terminée avec le code {result.ExitCode}.", result.Success ? OutputKind.Info : OutputKind.Error);
        }
        catch (OperationCanceledException)
        {
            Log.AppendLine("Tâche arrêtée par l’utilisateur.", OutputKind.Info);
        }
        catch (Exception ex) { Log.AppendLine("Tâche impossible : " + ex.Message, OutputKind.Error); }
        finally
        {
            if (ReferenceEquals(_taskCancellation, cancellation)) _taskCancellation = null;
            IsTaskBusy = false;
        }
    }

    private void HistoryUp()
    {
        if (_historyIndex <= 0) return;
        _historyIndex--;
        InputText = _history[_historyIndex];
    }

    private void HistoryDown()
    {
        if (_historyIndex < _history.Count - 1)
        {
            _historyIndex++;
            InputText = _history[_historyIndex];
        }
        else
        {
            _historyIndex = _history.Count;
            InputText = "";
        }
    }
}
