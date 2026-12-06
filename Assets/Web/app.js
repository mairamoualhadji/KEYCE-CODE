(() => {
  'use strict';

  // ==================== BRIDGE C# <-> WEBVIEW2 ====================
  let reqSeq = 0;
  const pending = new Map();
  const eventListeners = new Map();

  window.chrome?.webview?.addEventListener('message', (ev) => {
    const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
    if (!msg) return;
    if (msg.event) {
      const list = eventListeners.get(msg.event) || [];
      list.forEach((fn) => fn(msg.data));
      return;
    }
    if (msg.id && pending.has(msg.id)) {
      const { resolve, reject } = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.ok) resolve(msg.result);
      else reject(new Error(msg.error || 'Erreur inconnue'));
    }
  });

  function invoke(method, params = {}, timeoutMs = 10000) {
    const id = `req_${++reqSeq}`;
    return new Promise((resolve, reject) => {
      const timer = timeoutMs > 0 ? setTimeout(() => {
        pending.delete(id);
        reject(new Error(`Timeout (${Math.round(timeoutMs / 1000)}s) : ${method}`));
      }, timeoutMs) : null;
      pending.set(id, {
        resolve: (r) => { clearTimeout(timer); resolve(r); },
        reject: (e) => { clearTimeout(timer); reject(e); }
      });
      try {
        // WebView2 attend une CHAÎNE JSON, pas un objet
        window.chrome.webview.postMessage(JSON.stringify({ id, method, params }));
      } catch (err) {
        pending.delete(id);
        clearTimeout(timer);
        reject(err);
      }
    });
  }

  function onEvent(name, fn) {
    if (!eventListeners.has(name)) eventListeners.set(name, []);
    eventListeners.get(name).push(fn);
  }

  // ==================== STATE ====================
  const state = {
    theme: 'Dark',
    editorFontSize: 13,
    tabSize: 4,
    wordWrap: false,
    autoSave: false,
    autoSaveDelaySeconds: 60,
    formatOnSave: false,
    examMode: false,
    learningMode: false,
    showWelcome: true,
    ollamaModel: 'qwen2.5:3b',
    workspace: null,
    workspaceName: null,
    recentProjects: [],
    gitHubAccounts: [],
    tabs: [], // { id, path, name, language, content, savedContent, dirty, isDiff, originalContent }
    activeTabId: null,
    activeActivity: 'explorer',
    sidebarVisible: true,
    panelVisible: true,
    monacoReady: false,
    breakpoints: [], // { filePath, line }
    aiMode: 'chat'
  };

  let monacoEditor = null;
  let monacoDiffEditor = null;
  let suppressEditorChange = false;
  let breakpointDecorations = [];

  const LANG_MAP = {
    '.cs': 'csharp', '.py': 'python', '.js': 'javascript', '.mjs': 'javascript',
    '.ts': 'typescript', '.tsx': 'typescript', '.jsx': 'javascript',
    '.html': 'html', '.htm': 'html', '.css': 'css', '.scss': 'scss',
    '.json': 'json', '.xml': 'xml', '.md': 'markdown', '.sql': 'sql',
    '.c': 'c', '.h': 'c', '.cpp': 'cpp', '.hpp': 'cpp', '.java': 'java',
    '.go': 'go', '.rs': 'rust', '.php': 'php', '.rb': 'ruby',
    '.sh': 'shell', '.ps1': 'powershell', '.bat': 'bat', '.yaml': 'yaml', '.yml': 'yaml'
  };

  const LANG_LABELS = {
    plaintext: 'Texte brut', csharp: 'C#', python: 'Python', javascript: 'JavaScript',
    typescript: 'TypeScript', html: 'HTML', css: 'CSS', json: 'JSON',
    markdown: 'Markdown', c: 'C', cpp: 'C++', java: 'Java', go: 'Go',
    rust: 'Rust', php: 'PHP', sql: 'SQL', shell: 'Shell', powershell: 'PowerShell'
  };

  function detectLanguage(filename = '') {
    const dot = filename.lastIndexOf('.');
    if (dot < 0) return 'plaintext';
    return LANG_MAP[filename.slice(dot).toLowerCase()] || 'plaintext';
  }

  function fileIconClass(name, isDir) {
    if (isDir) return 'codicon-folder';
    const ext = name.includes('.') ? name.slice(name.lastIndexOf('.')).toLowerCase() : '';
    if (ext === '.json') return 'codicon-json';
    if (ext === '.md') return 'codicon-markdown';
    if (ext === '.html' || ext === '.xml') return 'codicon-code';
    if (ext === '.css' || ext === '.scss') return 'codicon-symbol-color';
    if (ext === '.png' || ext === '.jpg' || ext === '.jpeg' || ext === '.ico') return 'codicon-file-media';
    return 'codicon-file-code';
  }

  // ==================== MONACO INIT ====================
  function initMonaco() {
    return new Promise((resolve) => {
      window.require.config({ paths: { vs: 'vendor/monaco/vs' } });
      window.require(['vs/editor/editor.main'], () => {
        monacoEditor = monaco.editor.create(document.getElementById('monaco-container'), {
          value: '',
          language: 'plaintext',
          theme: state.theme === 'Light' ? 'vs' : 'vs-dark',
          automaticLayout: true,
          glyphMargin: true,
          fontFamily: '"Cascadia Code", Consolas, "Courier New", monospace',
          fontSize: state.editorFontSize,
          minimap: { enabled: true },
          scrollBeyondLastLine: false,
          smoothScrolling: true,
          cursorBlinking: 'smooth',
          renderWhitespace: 'selection',
          tabSize: state.tabSize,
          wordWrap: state.wordWrap ? 'on' : 'off'
        });

        monacoDiffEditor = monaco.editor.createDiffEditor(document.getElementById('monaco-diff-container'), {
          theme: state.theme === 'Light' ? 'vs' : 'vs-dark',
          automaticLayout: true,
          readOnly: true,
          renderSideBySide: true,
          fontFamily: '"Cascadia Code", Consolas, "Courier New", monospace',
          fontSize: 13
        });

        monacoEditor.onDidChangeModelContent(() => {
          if (suppressEditorChange) return;
          const tab = getActiveTab();
          if (!tab || tab.isDiff) return;
          tab.content = monacoEditor.getValue();
          tab.dirty = tab.content !== tab.savedContent;
          renderTabs();
          scheduleLiveDiagnostics(tab);
          if (state.autoSave && tab.path) scheduleAutoSave();
        });

        monacoEditor.onMouseDown((e) => {
          if (e.target.type === monaco.editor.MouseTargetType.GUTTER_GLYPH_MARGIN) {
            toggleBreakpointAtLine(e.target.position.lineNumber);
          }
        });

        monacoEditor.onDidChangeCursorPosition((e) => {
          document.getElementById('st-cursor').textContent = `Ln ${e.position.lineNumber}, Col ${e.position.column}`;
        });

        monaco.languages.registerCompletionItemProvider('csharp', {
          triggerCharacters: ['.', ' '],
          provideCompletionItems(model, position) {
            return invoke('code/complete', {
              source: model.getValue(),
              offset: model.getOffsetAt(position),
              extension: '.cs'
            }).then((items) => ({
              suggestions: (items || []).map((item) => ({
                label: item.displayText,
                insertText: item.insertText,
                kind: monaco.languages.CompletionItemKind.Text
              }))
            })).catch(() => ({ suggestions: [] }));
          }
        });

        state.monacoReady = true;
        resolve();
      });
    });
  }

  // ==================== THEME & LAYOUT ====================
  function applyTheme(theme) {
    state.theme = theme;
    document.body.classList.toggle('theme-light', theme === 'Light');
    if (state.monacoReady) {
      monaco.editor.setTheme(theme === 'Light' ? 'vs' : 'vs-dark');
    }
    invoke('settings/update', { theme }).catch(() => {});
  }

  function setSidebarVisible(visible) {
    state.sidebarVisible = visible;
    document.getElementById('sidebar').classList.toggle('hidden', !visible);
    document.getElementById('sidebar-resizer').style.display = visible ? 'block' : 'none';
    invoke('settings/update', { workbenchSidebarVisible: visible }).catch(() => {});
  }

  function setPanelVisible(visible) {
    state.panelVisible = visible;
    document.getElementById('bottom-panel').classList.toggle('hidden', !visible);
    document.getElementById('panel-resizer').style.display = visible ? 'block' : 'none';
    invoke('settings/update', { workbenchPanelVisible: visible }).catch(() => {});
  }

  function activateActivity(name) {
    if (state.activeActivity === name && state.sidebarVisible) {
      setSidebarVisible(false);
      return;
    }
    state.activeActivity = name;
    setSidebarVisible(true);
    document.querySelectorAll('.activity-item[data-activity]').forEach((el) => {
      el.classList.toggle('active', el.dataset.activity === name);
    });
    document.querySelectorAll('.sidebar-view').forEach((el) => {
      el.classList.toggle('active', el.id === `view-${name}`);
    });
    if (name === 'git') refreshGit();
    if (name === 'extensions') refreshExtensions();
  }

  function activateBottomTab(name) {
    setPanelVisible(true);
    document.querySelectorAll('.panel-tab').forEach((el) => {
      el.classList.toggle('active', el.dataset.panel === name);
    });
    document.querySelectorAll('.panel-pane').forEach((el) => {
      el.classList.toggle('active', el.id === `pane-${name}`);
    });
  }

  // ==================== TABS & EDITOR STAGE ====================
  function getActiveTab() {
    return state.tabs.find((t) => t.id === state.activeTabId) || null;
  }

  function showStage(mode) {
    const monacoEl = document.getElementById('monaco-container');
    const diffEl = document.getElementById('monaco-diff-container');
    const welcomeEl = document.getElementById('welcome-view');
    const emptyEl = document.getElementById('empty-editor-view');
    const bc = document.getElementById('breadcrumbs');

    monacoEl.classList.toggle('visible', mode === 'editor');
    diffEl.classList.toggle('visible', mode === 'diff');
    welcomeEl.classList.toggle('visible', mode === 'welcome');
    emptyEl.classList.toggle('visible', mode === 'empty');
    bc.classList.toggle('hidden', mode !== 'editor' && mode !== 'diff');
  }

  function openOrFocusTab({ path, name, content, isDiff = false, originalContent = '' }) {
    const existing = state.tabs.find((t) => t.path === path && t.isDiff === isDiff && path);
    if (existing) {
      state.activeTabId = existing.id;
      syncEditorToActiveTab();
      return;
    }
    const id = `tab_${Date.now()}_${Math.random().toString(36).slice(2, 6)}`;
    const tab = {
      id,
      path: path || null,
      name: name || 'Sans-titre.txt',
      language: detectLanguage(name || ''),
      content: content ?? '',
      savedContent: content ?? '',
      dirty: false,
      isDiff,
      originalContent
    };
    state.tabs.push(tab);
    state.activeTabId = id;
    syncEditorToActiveTab();
    persistOpenTabs();
  }

  function persistOpenTabs() {
    const openFiles = state.tabs
      .filter((tab) => tab.path && !tab.isDiff)
      .map((tab) => tab.path);
    invoke('settings/update', { openFiles }).catch(() => {});
  }

  function syncEditorToActiveTab() {
    renderTabs();
    const tab = getActiveTab();
    if (!tab) {
      document.getElementById('st-lang').textContent = '{ } Texte brut';
      showStage(state.showWelcome && state.tabs.length === 0 && !state.workspace ? 'welcome' : 'empty');
      return;
    }

    document.getElementById('breadcrumbs').textContent = tab.path || tab.name;
    document.getElementById('st-lang').textContent = `{ } ${LANG_LABELS[tab.language] || tab.language}`;

    if (tab.isDiff) {
      showStage('diff');
      if (state.monacoReady) {
        const orig = monaco.editor.createModel(tab.originalContent || '', tab.language);
        const mod = monaco.editor.createModel(tab.content || '', tab.language);
        monacoDiffEditor.setModel({ original: orig, modified: mod });
      }
      return;
    }

    showStage('editor');
    if (state.monacoReady) {
      suppressEditorChange = true;
      const model = monaco.editor.createModel(tab.content, tab.language);
      monacoEditor.setModel(model);
      suppressEditorChange = false;
      monacoEditor.focus();
    }
  }

  function closeTab(id) {
    const idx = state.tabs.findIndex((t) => t.id === id);
    if (idx < 0) return;
    const closing = state.tabs[idx];
    if (closing.dirty && !confirm(`Le fichier « ${closing.name} » contient des modifications non enregistrées. Fermer quand même ?`)) return;
    state.tabs.splice(idx, 1);
    if (state.activeTabId === id) {
      const next = state.tabs[Math.min(idx, state.tabs.length - 1)] || null;
      state.activeTabId = next ? next.id : null;
    }
    syncEditorToActiveTab();
    persistOpenTabs();
  }

  function renderTabs() {
    const list = document.getElementById('tabs-list');
    list.innerHTML = '';
    state.tabs.forEach((tab) => {
      const el = document.createElement('div');
      el.className = `editor-tab${tab.id === state.activeTabId ? ' active' : ''}${tab.dirty ? ' dirty' : ''}`;
      el.innerHTML = `
        <span class="codicon ${tab.isDiff ? 'codicon-diff' : fileIconClass(tab.name, false)}"></span>
        <span class="tab-title">${escapeHtml(tab.isDiff ? `${tab.name} (Diff)` : tab.name)}</span>
        <span class="tab-dirty"></span>
        <span class="tab-close codicon codicon-close" title="Fermer"></span>
      `;
      el.addEventListener('click', (e) => {
        if (e.target.classList.contains('tab-close')) {
          e.stopPropagation();
          closeTab(tab.id);
          return;
        }
        state.activeTabId = tab.id;
        syncEditorToActiveTab();
      });
      el.addEventListener('auxclick', (e) => {
        if (e.button === 1) {
          e.stopPropagation();
          closeTab(tab.id);
        }
      });
      el.addEventListener('contextmenu', (e) => {
        e.preventDefault();
        showContextMenu(el, [
          { label: 'Enregistrer', shortcut: 'Ctrl+S', action: () => { state.activeTabId = tab.id; saveActiveTab(); } },
          { sep: true },
          { label: 'Fermer', shortcut: 'Ctrl+W', action: () => closeTab(tab.id) },
          { label: 'Fermer les autres', action: () => {
            if (state.tabs.some((other) => other.id !== tab.id && other.dirty) && !confirm('D’autres fichiers contiennent des modifications non enregistrées. Fermer quand même ?')) return;
            state.tabs = [tab]; state.activeTabId = tab.id; syncEditorToActiveTab(); persistOpenTabs();
          } },
          { label: 'Fermer tout', action: closeAllTabs }
        ]);
      });
      list.appendChild(el);
    });
  }

  async function saveActiveTab() {
    const tab = getActiveTab();
    if (!tab || tab.isDiff) return;
    const res = await invoke('file/save', {
      path: tab.path,
      suggestedName: tab.name,
      content: tab.content
    });
    if (res?.saved) {
      tab.path = res.path;
      tab.name = res.name;
      tab.language = detectLanguage(res.name);
      tab.content = res.content ?? tab.content;
      tab.savedContent = tab.content;
      tab.dirty = false;
      syncEditorToActiveTab();
      refreshTree();
      refreshGit();
      persistOpenTabs();
    }
  }

  // ==================== EXPLORER TREE ====================
  async function openFolderDialog() {
    const res = await invoke('workspace/pickFolder');
    if (res?.workspace) applyWorkspaceLoaded(res);
  }

  async function openFolderPath(path) {
    const res = await invoke('workspace/openFolder', { path });
    if (res?.workspace) applyWorkspaceLoaded(res);
  }

  function applyWorkspaceLoaded(res) {
    state.workspace = res.workspace;
    state.workspaceName = res.workspaceName;
    updateTerminalWorkingDirectory(res.workspace);
    const terminalLog = document.getElementById('terminal-log');
    if (terminalLog) terminalLog.textContent = `Dossier du projet : ${res.workspace}\n`;
    activateBottomTab('terminal');
    document.getElementById('titlebar-workspace-label').textContent = `${res.workspaceName} — KEYCE CODE`;
    document.getElementById('explorer-title').textContent = res.workspaceName.toUpperCase();
    renderTreeNodes(document.getElementById('explorer-tree'), res.tree || [], 0);
    if (!getActiveTab()) showStage('empty');
    refreshGit();
  }

  function updateTerminalWorkingDirectory(path) {
    const label = document.getElementById('terminal-working-directory');
    if (!label) return;
    label.textContent = path || '~';
    label.title = path || 'Dossier courant du terminal';
  }

  async function refreshTree() {
    if (!state.workspace) return;
    const tree = await invoke('workspace/listTree', { path: state.workspace });
    renderTreeNodes(document.getElementById('explorer-tree'), tree || [], 0);
  }

  function renderTreeNodes(container, items, depth) {
    container.innerHTML = '';
    if (!items.length && depth === 0) {
      container.innerHTML = '<div class="empty-side-msg">Dossier vide.</div>';
      return;
    }
    items.forEach((item) => {
      const row = document.createElement('div');
      row.className = 'tree-row';
      row.style.paddingLeft = `${10 + depth * 14}px`;
      const chevron = item.isDirectory ? '<span class="codicon codicon-chevron-right"></span>' : '<span style="width:14px;display:inline-block"></span>';
      row.innerHTML = `${chevron}<span class="codicon ${fileIconClass(item.name, item.isDirectory)}"></span><span>${escapeHtml(item.name)}</span>`;

      row.addEventListener('contextmenu', (e) => {
        e.preventDefault();
        showContextMenu(row, [
          {
            label: 'Renommer…',
            action: async () => {
              const newName = prompt(`Renommer « ${item.name} » en :`, item.name);
              if (!newName || newName === item.name) return;
              await invoke('workspace/rename', { path: item.path, newName });
              refreshTree();
            }
          },
          {
            label: 'Supprimer',
            action: async () => {
              if (!confirm(`Supprimer « ${item.name} » ?`)) return;
              await invoke('workspace/delete', { path: item.path });
              refreshTree();
            }
          }
        ]);
      });

      if (item.isDirectory) {
        const sub = document.createElement('div');
        sub.style.display = 'none';
        let loaded = false;
        row.addEventListener('click', async () => {
          const open = sub.style.display === 'block';
          sub.style.display = open ? 'none' : 'block';
          row.querySelector('.codicon-chevron-right, .codicon-chevron-down').className =
            `codicon ${open ? 'codicon-chevron-right' : 'codicon-chevron-down'}`;
          if (!loaded) {
            loaded = true;
            const children = await invoke('workspace/listTree', { path: item.path });
            renderTreeNodes(sub, children || [], depth + 1);
          }
        });
        container.appendChild(row);
        container.appendChild(sub);
      } else {
        row.addEventListener('click', async () => {
          document.querySelectorAll('.tree-row.selected').forEach((r) => r.classList.remove('selected'));
          row.classList.add('selected');
          const file = await invoke('file/read', { path: item.path });
          if (file) openOrFocusTab(file);
        });
        container.appendChild(row);
      }
    });
  }

  // ==================== SEARCH, GIT, RUN, EXTENSIONS, AI ====================
  async function runWorkspaceSearch() {
    const query = document.getElementById('search-query').value;
    const caseSensitive = document.getElementById('opt-case').classList.contains('active');
    const regex = document.getElementById('opt-regex').classList.contains('active');
    const results = await invoke('search/inFiles', { query, caseSensitive, regex });
    const box = document.getElementById('search-results');
    box.innerHTML = '';
    if (!results?.length) {
      box.innerHTML = '<div class="empty-side-msg">Aucun résultat trouvé.</div>';
      return;
    }
    results.forEach((r) => {
      const row = document.createElement('div');
      row.className = 'git-file-row';
      row.innerHTML = `<span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap;"><strong>${escapeHtml(r.relativePath)}</strong>:${r.line} — ${escapeHtml(r.text)}</span>`;
      row.addEventListener('click', async () => {
        const file = await invoke('file/read', { path: r.filePath });
        if (file) {
          openOrFocusTab(file);
          setTimeout(() => monacoEditor?.revealLineInCenter(r.line), 30);
        }
      });
      box.appendChild(row);
    });
  }

  async function refreshGit() {
    const status = await invoke('git/status').catch(() => ({ isRepo: false, files: [] }));
    document.getElementById('st-branch-name').textContent = status.branch || 'aucun git';
    const badge = document.getElementById('git-badge');
    const count = status.files?.length || 0;
    badge.textContent = String(count);
    badge.classList.toggle('hidden', count === 0);

    const list = document.getElementById('git-files-list');
    list.innerHTML = '';
    if (!status.isRepo) {
      list.innerHTML = '<div class="empty-side-msg">Aucun dépôt Git détecté dans le dossier ouvert.</div>';
      return;
    }
    if (!count) {
      list.innerHTML = '<div class="empty-side-msg">Aucune modification en attente.</div>';
      return;
    }
    status.files.forEach((f) => {
      const code = (f.workTreeStatus || f.indexStatus || 'M').trim()[0] || 'M';
      const row = document.createElement('div');
      row.className = 'git-file-row';
      row.innerHTML = `
        <span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap;" title="Cliquer pour voir le Diff">${escapeHtml(f.path)}</span>
        <span style="display:flex;align-items:center;gap:4px;">
          <button class="icon-btn" title="${f.staged ? 'Désindexer' : 'Indexer'}"><span class="codicon ${f.staged ? 'codicon-remove' : 'codicon-add'}"></span></button>
          <span class="git-badge ${code}">${code}</span>
        </span>
      `;
      row.querySelector('button').addEventListener('click', async (e) => {
        e.stopPropagation();
        await invoke(f.staged ? 'git/unstage' : 'git/stage', { path: f.path });
        refreshGit();
      });
      row.addEventListener('click', async () => {
        const diff = await invoke('git/diff', { path: f.path });
        openOrFocusTab({
          path: diff.path,
          name: diff.name,
          content: diff.modified,
          originalContent: diff.original,
          isDiff: true
        });
      });
      list.appendChild(row);
    });
  }

  async function refreshExtensions() {
    const res = await invoke('extensions/list').catch(() => ({ blocked: false, items: [] }));
    const list = document.getElementById('extensions-list');
    list.innerHTML = '';
    if (res.blocked) {
      list.innerHTML = '<div class="empty-side-msg">Extensions bloquées en Mode Examen.</div>';
      return;
    }
    if (!res.items?.length) {
      list.innerHTML = '<div class="empty-side-msg">Aucune extension installée dans le workspace.</div>';
      return;
    }
    res.items.forEach((ext) => {
      const row = document.createElement('div');
      row.className = 'walkthrough-card';
      row.style.margin = '8px 12px';
      row.innerHTML = `<strong>${escapeHtml(ext.name)} <small style="color:var(--text-muted)">v${escapeHtml(ext.version)}</small></strong><span>${ext.loaded ? 'Active' : escapeHtml(ext.error || 'Inactive')}</span>`;
      list.appendChild(row);
    });
  }

  async function runActiveFile(buildOnly = false) {
    const tab = getActiveTab();
    if (!tab || !tab.path) {
      if (state.workspace) return runProject(buildOnly);
      appendLog('output-log', 'Enregistrez le fichier ou ouvrez un projet avant de le compiler ou de l’exécuter.\n');
      activateBottomTab('output');
      return;
    }
    if (tab.dirty) await saveActiveTab();
    document.getElementById('output-log').textContent = '';
    activateBottomTab('output');
    try {
      const res = await invoke(buildOnly ? 'run/build' : 'run/file', { path: tab.path });
      updateDiagnostics(res.diagnostics || []);
    } catch (err) {
      appendLog('output-log', `\n[Erreur] ${err.message}\n`);
    }
  }

  async function runProject(buildOnly = false) {
    const path = state.workspace || getActiveTab()?.path;
    if (!path) {
      appendLog('output-log', 'Ouvrez un dossier ou une solution avant de lancer le projet.\n');
      activateBottomTab('output');
      return;
    }
    updateTerminalWorkingDirectory(state.workspace || path);
    if (buildOnly) {
      document.getElementById('output-log').textContent = '';
      activateBottomTab('output');
      try {
        const res = await invoke('run/build', { path });
        updateDiagnostics(res.diagnostics || []);
      } catch (err) {
        appendLog('output-log', `\n[Erreur] ${err.message}\n`);
      }
      return;
    }

    document.getElementById('terminal-log').textContent = '';
    activateBottomTab('terminal');
    appendLog('terminal-log', `${state.workspace || path}> dotnet run\n`);
    try {
      const res = await invoke('run/project', { path }, 0);
      if (res?.project) updateTerminalWorkingDirectory(state.workspace || path);
      if (!res?.success && res?.exitCode !== undefined)
        appendLog('terminal-log', `\nLe programme s’est terminé avec le code ${res.exitCode}.\n`);
    } catch (err) {
      appendLog('terminal-log', `\n[Erreur] ${err.message}\n`);
    }
  }

  async function connectGitHub(forceLogin = false) {
    try {
      const status = await invoke('github/status');
      if (!status.available) {
        appendLog('output-log', `[GitHub] Git Credential Manager est indisponible${status.error ? ` : ${status.error}` : '. Installez ou mettez à jour Git for Windows, puis réessayez.'}\n`);
        activateBottomTab('output');
        return;
      }
      state.gitHubAccounts = status.accounts || [];
      if (state.gitHubAccounts.length && !forceLogin) {
        const storeNote = status.credentialStore === 'dpapi' ? ' Le stockage sécurisé DPAPI est utilisé car le coffre Windows est inaccessible.' : '';
        appendLog('output-log', `[GitHub] Le compte ${state.gitHubAccounts[0]} est déjà connecté. Les opérations Git peuvent réutiliser ses identifiants.${storeNote}\n`);
        activateBottomTab('output');
        return;
      }
      const result = await invoke('github/login', {}, 0);
      state.gitHubAccounts = result.accounts || [];
      appendLog('output-log', result.error
        ? `[GitHub] ${result.error}\n`
        : state.gitHubAccounts.length
        ? `[GitHub] Connecté avec le compte ${state.gitHubAccounts[0]}.${status.credentialStore === 'dpapi' ? ' Stockage sécurisé DPAPI utilisé car le coffre Windows est inaccessible.' : ' Les opérations Git pourront utiliser ces identifiants.'}\n`
        : '[GitHub] La connexion s’est terminée, mais aucun compte n’a été retourné par Git Credential Manager.\n');
      activateBottomTab('output');
    } catch (err) {
      appendLog('output-log', `[GitHub] Connexion impossible : ${err.message}\n`);
      activateBottomTab('output');
    }
  }

  let autoSaveTimer = null;
  function scheduleAutoSave() {
    clearTimeout(autoSaveTimer);
    autoSaveTimer = setTimeout(() => {
      if (state.autoSave) saveActiveTab();
    }, state.autoSaveDelaySeconds * 1000);
  }

  let liveDiagTimer = null;
  function scheduleLiveDiagnostics(tab) {
    if (!tab || tab.language !== 'csharp') return;
    clearTimeout(liveDiagTimer);
    liveDiagTimer = setTimeout(async () => {
      try {
        const diags = await invoke('code/liveAnalyze', { source: tab.content, extension: '.cs' });
        if (!state.monacoReady || !monacoEditor.getModel()) return;
        const markers = (diags || []).map((d) => ({
          severity: (d.severity || '').toLowerCase().includes('err') ? monaco.MarkerSeverity.Error : monaco.MarkerSeverity.Warning,
          message: d.message,
          startLineNumber: Math.max(1, d.line || 1),
          startColumn: Math.max(1, d.column || 1),
          endLineNumber: Math.max(1, d.endLine || d.line || 1),
          endColumn: Math.max(1, d.endColumn || (d.column || 1) + 1)
        }));
        monaco.editor.setModelMarkers(monacoEditor.getModel(), 'keyce-roslyn', markers);
        updateDiagnostics((diags || []).map((d) => ({
          severity: (d.severity || '').toLowerCase().includes('err') ? 'error' : 'warning',
          line: d.line || 1,
          message: `${d.code ? `[${d.code}] ` : ''}${d.message}`
        })));
      } catch { }
    }, 350);
  }

  function toggleBreakpointAtLine(line) {
    const tab = getActiveTab();
    if (!tab || !tab.path) return;
    const idx = state.breakpoints.findIndex((b) => b.filePath === tab.path && b.line === line);
    if (idx >= 0) state.breakpoints.splice(idx, 1);
    else state.breakpoints.push({ filePath: tab.path, line });
    renderBreakpoints();
  }

  function renderBreakpoints() {
    const tab = getActiveTab();
    if (state.monacoReady && monacoEditor) {
      const decs = tab?.path
        ? state.breakpoints
            .filter((b) => b.filePath === tab.path)
            .map((b) => ({
              range: new monaco.Range(b.line, 1, b.line, 1),
              options: { isWholeLine: false, glyphMarginClassName: 'monaco-breakpoint-glyph' }
            }))
        : [];
      breakpointDecorations = monacoEditor.deltaDecorations(breakpointDecorations, decs);
    }
    const el = document.getElementById('debug-breakpoints-list');
    if (el) {
      el.innerHTML = state.breakpoints.length
        ? state.breakpoints.map((b) => `<div style="padding:2px 0;">● ${escapeHtml(b.filePath.split(/[\\/]/).pop())}:${b.line}</div>`).join('')
        : 'Aucun point d’arrêt.';
    }
  }

  async function formatActiveDocument() {
    const tab = getActiveTab();
    if (!tab || tab.isDiff) return;
    const ext = tab.name.includes('.') ? tab.name.slice(tab.name.lastIndexOf('.')) : '.txt';
    const res = await invoke('code/format', { source: tab.content, extension: ext });
    if (res?.text && res.text !== tab.content && monacoEditor) {
      monacoEditor.setValue(res.text);
    }
  }

  async function renameActiveSymbol() {
    const tab = getActiveTab();
    if (!tab || tab.isDiff || !monacoEditor) return;
    const pos = monacoEditor.getPosition();
    const model = monacoEditor.getModel();
    if (!pos || !model) return;
    const offset = model.getOffsetAt(pos);
    const word = model.getWordAtPosition(pos)?.word || '';
    const newName = prompt(`Renommer le symbole « ${word} » en :`, word);
    if (!newName || newName === word) return;
    const res = await invoke('code/rename', { source: tab.content, offset, newName });
    if (res?.text) {
      monacoEditor.setValue(res.text);
      appendLog('output-log', `Symbole renommé : ${res.oldName} -> ${res.newName} (${res.occurrences} occurrences)\n`);
    }
  }

  async function startDebuggingSession() {
    const tab = getActiveTab();
    if (!tab || !tab.path) {
      appendLog('output-log', 'Enregistrez ou ouvrez un programme exécutable avant de déboguer.\n');
      activateBottomTab('output');
      return;
    }
    activateBottomTab('output');
    try {
      await invoke('debug/start', { path: tab.path, breakpoints: state.breakpoints });
      await refreshDebugStatus();
    } catch (err) {
      appendLog('output-log', `[Debug] ${err.message}\n`);
    }
  }

  async function refreshDebugStatus() {
    const status = await invoke('debug/status').catch(() => ({ isRunning: false }));
    document.getElementById('debug-toolbar').style.display = status.isRunning ? 'flex' : 'none';
    return status;
  }

  async function showNotifications(anchor) {
    const terminal = await invoke('terminal/status').catch(() => ({ isRunning: false }));
    const unsaved = state.tabs.filter((tab) => tab.dirty).length;
    const items = [
      { label: unsaved ? `● ${unsaved} fichier(s) non enregistré(s)` : '✓ Aucun fichier non enregistré', action: () => { if (unsaved) saveAllOpenTabs(); } },
      { label: terminal.isRunning ? '● Une commande est en cours dans le terminal' : '✓ Terminal disponible', action: () => activateBottomTab('terminal') },
      { label: state.gitHubAccounts.length ? `✓ GitHub : ${state.gitHubAccounts[0]}` : 'GitHub non connecté', action: () => document.getElementById('btn-account-menu').click() },
      { label: state.examMode ? '● Mode Examen actif' : 'Mode normal actif', action: () => {} },
      { label: state.learningMode ? '✓ Mode Apprentissage actif' : 'Mode Apprentissage inactif', action: toggleLearningMode }
    ];
    showContextMenu(anchor, items);
  }

  async function runWorkspaceTests() {
    document.getElementById('output-log').textContent = '';
    activateBottomTab('output');
    appendLog('output-log', 'Exécution des tests en cours…\n');
    try {
      const res = await invoke('tests/run', { path: state.workspace });
      appendLog('output-log', `\nTests : ${res.passed} réussis, ${res.failed} échoués, ${res.skipped} ignorés.\n`);
    } catch (err) {
      appendLog('output-log', `[Tests] ${err.message}\n`);
    }
  }

  async function showInstalledTools() {
    activateBottomTab('output');
    const log = document.getElementById('output-log');
    log.textContent = 'Inspection des outils installés…\n';
    const tools = await invoke('tools/list');
    log.textContent = tools.map((t) => `${t.isAvailable ? '✅' : '❌'} ${t.name} — ${t.version || t.message}`).join('\n') + '\n';
  }

  async function showGitHistory() {
    activateBottomTab('output');
    const log = document.getElementById('output-log');
    const commits = await invoke('git/history');
    log.textContent = commits.length
      ? commits.map((c) => `${c.hash} | ${c.date} | ${c.author} — ${c.subject}`).join('\n') + '\n'
      : 'Aucun historique Git disponible.\n';
  }

  function updateDiagnostics(diags) {
    const errCount = diags.filter((d) => d.severity === 'error').length;
    const warnCount = diags.filter((d) => d.severity === 'warning').length;
    document.getElementById('st-errors').textContent = String(errCount);
    document.getElementById('st-warnings').textContent = String(warnCount);
    document.getElementById('problems-count').textContent = String(diags.length);
    const log = document.getElementById('problems-log');
    log.textContent = diags.length
      ? diags.map((d) => `[${d.severity.toUpperCase()}] Ligne ${d.line}: ${d.message}`).join('\n')
      : 'Aucun problème détecté dans l’espace de travail.';
  }

  const aiConversation = [];
  let aiRequestInProgress = false;

  async function sendAiPrompt() {
    if (aiRequestInProgress) return;
    const input = document.getElementById('ai-prompt');
    const prompt = input.value.trim();
    if (!prompt) return;
    input.value = '';
    const box = document.getElementById('ai-messages');
    box.innerHTML += `<div class="ai-msg user">${escapeHtml(prompt)}</div>`;
    const pendingMessage = document.createElement('div');
    pendingMessage.className = 'ai-msg assistant';
    pendingMessage.textContent = 'KEYCE IA réfléchit…';
    box.appendChild(pendingMessage);
    const sendButton = document.getElementById('btn-ai-send');
    sendButton.disabled = true;
    aiRequestInProgress = true;
    box.scrollTop = box.scrollHeight;

    const tab = getActiveTab();
    try {
      if (state.aiMode === 'agent') {
        const plan = await invoke('ai/generatePlan', { prompt }, 300000);
        pendingMessage.remove();
        const summary = (plan.changes || []).map((c) => `--- ${c.relativePath} ---\n${c.preview || '(aperçu non disponible)'}`).join('\n\n') || 'Aucune modification proposée.';
        box.innerHTML += `<div class="ai-msg assistant"><div class="ai-meta">AGENT IA — aperçu de ${plan.count} fichier(s)</div><pre class="ai-plan-preview">${escapeHtml(summary)}</pre><div class="ai-meta">Vérifie l’aperçu puis clique sur « Appliquer le plan » pour écrire les fichiers.</div></div>`;
        document.getElementById('ai-agent-actions').style.display = plan.count > 0 ? 'flex' : 'none';
      } else {
        const res = await invoke('ai/chat', {
          prompt,
          history: aiConversation.slice(-20),
          activeFile: tab?.path || null,
          activeContent: tab?.content || null
        }, 300000);
        pendingMessage.remove();
        box.innerHTML += `<div class="ai-msg assistant"><div class="ai-meta">${escapeHtml(res.provider)} • ${escapeHtml(res.model)}</div>${escapeHtml(res.content)}</div>`;
        aiConversation.push({ role: 'user', content: prompt }, { role: 'assistant', content: res.content });
      }
    } catch (err) {
      pendingMessage.remove();
      box.innerHTML += `<div class="ai-msg error">${escapeHtml(err.message)}</div>`;
    } finally {
      aiRequestInProgress = false;
      sendButton.disabled = false;
    }
    box.scrollTop = box.scrollHeight;
  }

  // ==================== COMMAND PALETTE & MENUS ====================
  const COMMANDS = [
    { label: 'Fichier : Nouveau fichier', shortcut: 'Ctrl+N', action: () => openOrFocusTab({ name: 'sans-titre.txt', content: '' }) },
    { label: 'Fichier : Ouvrir un fichier…', shortcut: 'Ctrl+O', action: async () => { const f = await invoke('workspace/pickFile'); if (f) openOrFocusTab(f); } },
    { label: 'Fichier : Ouvrir un dossier…', shortcut: 'Ctrl+K O', action: openFolderDialog },
    { label: 'Fichier : Enregistrer', shortcut: 'Ctrl+S', action: saveActiveTab },
    { label: 'Édition : Formater le document (C#)', shortcut: 'Shift+Alt+F', action: formatActiveDocument },
    { label: 'Édition : Renommer le symbole', shortcut: 'F2', action: renameActiveSymbol },
    { label: 'Affichage : Basculer la barre latérale', shortcut: 'Ctrl+B', action: () => setSidebarVisible(!state.sidebarVisible) },
    { label: 'Affichage : Basculer le panneau inférieur', shortcut: 'Ctrl+J', action: () => setPanelVisible(!state.panelVisible) },
    { label: 'Affichage : Retour à la ligne automatique', shortcut: 'Alt+Z', action: () => { state.wordWrap = !state.wordWrap; monacoEditor?.updateOptions({ wordWrap: state.wordWrap ? 'on' : 'off' }); } },
    { label: 'Préférences : Paramètres…', shortcut: 'Ctrl+,', action: () => openSettingsModal() },
    { label: 'Préférences : Thème Sombre (Dark Modern)', shortcut: '', action: () => applyTheme('Dark') },
    { label: 'Préférences : Thème Clair (Light Modern)', shortcut: '', action: () => applyTheme('Light') },
    { label: 'Exécuter : Lancer le projet', shortcut: 'F5', action: () => runProject(false) },
    { label: 'Exécuter : Compiler le projet', shortcut: 'Ctrl+Shift+B', action: () => runProject(true) },
    { label: 'Exécuter : Lancer le fichier actif', action: () => runActiveFile(false) },
    { label: 'Exécuter : Démarrer le débogage (vsdbg)', shortcut: '', action: startDebuggingSession },
    { label: 'Tests : Exécuter les tests du projet', shortcut: '', action: runWorkspaceTests },
    { label: 'Outils : Inspecter les outils installés', shortcut: '', action: showInstalledTools },
    { label: 'KEYCE : Basculer le Mode Examen', shortcut: '', action: toggleExamMode }
  ];

  let paletteMode = '>';

  function openPalette(initial = '>') {
    paletteMode = initial;
    const overlay = document.getElementById('overlay-backdrop');
    const pal = document.getElementById('command-palette');
    const inp = document.getElementById('palette-input');
    overlay.classList.add('visible');
    pal.classList.add('visible');
    inp.value = initial;
    inp.focus();
    renderPaletteItems(initial);
  }

  function openSettingsModal() {
    document.getElementById('set-theme').value = state.theme;
    document.getElementById('set-fontsize').value = state.editorFontSize;
    document.getElementById('set-tabsize').value = state.tabSize;
    document.getElementById('set-wordwrap').checked = state.wordWrap;
    document.getElementById('set-autosave').checked = state.autoSave;
    document.getElementById('set-autosave-delay').value = state.autoSaveDelaySeconds;
    document.getElementById('set-format-on-save').checked = state.formatOnSave;
    document.getElementById('set-ollama-model').value = state.ollamaModel;
    document.getElementById('overlay-backdrop').classList.add('visible');
    document.getElementById('settings-modal').classList.add('visible');
  }

  function closeOverlays() {
    document.getElementById('overlay-backdrop').classList.remove('visible');
    document.getElementById('command-palette').classList.remove('visible');
    document.getElementById('context-menu').classList.remove('visible');
    document.getElementById('settings-modal').classList.remove('visible');
    document.getElementById('ai-config-modal').classList.remove('visible');
    document.getElementById('preview-modal').classList.remove('visible');
  }

  async function openAiConfigModal() {
    const cfg = await invoke('ai/getConfig');
    document.getElementById('ai-cfg-g1').value = '';
    document.getElementById('ai-cfg-g1').placeholder = cfg.hasGemini1 ? '•••••• (configurée)' : 'AIza...';
    document.getElementById('ai-cfg-g2').value = '';
    document.getElementById('ai-cfg-g2').placeholder = cfg.hasGemini2 ? '•••••• (configurée)' : 'AIza...';
    document.getElementById('ai-cfg-gmodel').value = cfg.geminiModel || 'gemini-3.5-flash-lite';
    document.getElementById('ai-cfg-q1').value = '';
    document.getElementById('ai-cfg-q1').placeholder = cfg.hasGroq1 ? '•••••• (configurée)' : 'gsk_...';
    document.getElementById('ai-cfg-q2').value = '';
    document.getElementById('ai-cfg-q2').placeholder = cfg.hasGroq2 ? '•••••• (configurée)' : 'gsk_...';
    document.getElementById('ai-cfg-qmodel').value = cfg.groqModel || 'llama-3.1-8b-instant';
    document.getElementById('ai-cfg-oep').value = cfg.ollamaEndpoint || 'http://localhost:11434';
    document.getElementById('ai-cfg-omodel').value = cfg.ollamaModel || 'qwen2.5:3b';
    document.getElementById('ai-cfg-provider').value = cfg.aiProviderPreference || 'Auto';
    document.getElementById('ai-config-status').textContent = '';
    document.getElementById('overlay-backdrop').classList.add('visible');
    document.getElementById('ai-config-modal').classList.add('visible');
  }

  async function openPreview() {
    const tab = getActiveTab();
    if (!tab) {
      appendLog('output-log', 'Ouvrez un fichier HTML, CSS ou Markdown pour lancer l’aperçu.\n');
      activateBottomTab('output');
      return;
    }
    try {
      const res = await invoke('preview/render', { path: tab.path || tab.name, content: tab.content });
      document.getElementById('preview-modal-title').textContent = `Aperçu — ${tab.name}`;
      document.getElementById('preview-frame').srcdoc = res.html;
      document.getElementById('overlay-backdrop').classList.add('visible');
      document.getElementById('preview-modal').classList.add('visible');
    } catch (err) {
      appendLog('output-log', `[Aperçu] ${err.message}\n`);
      activateBottomTab('output');
    }
  }

  async function toggleLearningMode() {
    const res = await invoke('learning/toggle');
    state.learningMode = !!res.learningMode;
    const btn = document.getElementById('st-learning');
    btn.classList.toggle('learning-active', state.learningMode);
    document.getElementById('st-learning-label').textContent = state.learningMode ? 'Apprentissage: ON' : 'Apprentissage: OFF';
  }

  async function analyzeActiveCode() {
    const tab = getActiveTab();
    if (!tab) return;
    activateBottomTab('problems');
    const diags = await invoke('code/liveAnalyze', { source: tab.content, extension: '.cs' });
    updateDiagnostics((diags || []).map((d) => ({
      severity: (d.severity || '').toLowerCase().includes('err') ? 'error' : 'warning',
      line: d.line || 1,
      message: `${d.code ? `[${d.code}] ` : ''}${d.message}`
    })));
  }

  async function findSymbolReferences() {
    const tab = getActiveTab();
    if (!tab || !monacoEditor) return;
    const pos = monacoEditor.getPosition();
    const model = monacoEditor.getModel();
    if (!pos || !model) return;
    const refs = await invoke('code/references', { source: tab.content, offset: model.getOffsetAt(pos) });
    activateBottomTab('output');
    const log = document.getElementById('output-log');
    log.textContent = (refs || []).length
      ? refs.map((r) => `${r.name} — Ligne ${r.line}, Col ${r.column}`).join('\n') + '\n'
      : 'Aucune référence trouvée.\n';
  }

  async function saveAllOpenTabs() {
    for (const tab of state.tabs) {
      if (tab.dirty && !tab.isDiff && tab.path) {
        const result = await invoke('file/saveFormatted', { path: tab.path, content: tab.content });
        tab.content = result.content ?? tab.content;
        tab.savedContent = tab.content;
        tab.dirty = false;
      }
    }
    renderTabs();
    persistOpenTabs();
  }

  function closeAllTabs() {
    if (state.tabs.some((tab) => tab.dirty) && !confirm('Des fichiers contiennent des modifications non enregistrées. Fermer tous les onglets quand même ?')) return;
    state.tabs = [];
    state.activeTabId = null;
    syncEditorToActiveTab();
    persistOpenTabs();
  }

  function adjustFontSize(delta) {
    state.editorFontSize = Math.max(10, Math.min(28, state.editorFontSize + delta));
    monacoEditor?.updateOptions({ fontSize: state.editorFontSize });
    invoke('settings/update', { editorFontSize: state.editorFontSize }).catch(() => {});
  }

  function setTabSize(size) {
    state.tabSize = size;
    monacoEditor?.updateOptions({ tabSize: size });
    document.getElementById('st-spaces').textContent = `Espaces: ${size}`;
    invoke('settings/update', { tabSize: size }).catch(() => {});
  }

  async function renderPaletteItems(raw) {
    const list = document.getElementById('palette-list');
    list.innerHTML = '';
    const q = raw.trim();

    if (q.startsWith('@')) {
      const tab = getActiveTab();
      if (!tab) {
        list.innerHTML = '<div class="palette-item"><span>Aucun fichier actif pour lister les symboles.</span></div>';
        return;
      }
      const term = q.slice(1).trim().toLowerCase();
      const syms = await invoke('code/symbols', { source: tab.content });
      (syms || []).filter((s) => s.name.toLowerCase().includes(term)).forEach((s, i) => {
        const row = document.createElement('div');
        row.className = `palette-item${i === 0 ? ' selected' : ''}`;
        row.innerHTML = `<span><span class="codicon codicon-symbol-method"></span> ${escapeHtml(s.name)}</span><span class="palette-shortcut">${escapeHtml(s.kind)} : Ligne ${s.line}</span>`;
        row.onclick = () => {
          closeOverlays();
          monacoEditor?.revealLineInCenter(s.line);
          monacoEditor?.setPosition({ lineNumber: s.line, column: s.column || 1 });
          monacoEditor?.focus();
        };
        list.appendChild(row);
      });
      return;
    }

    if (q.startsWith(':')) {
      const line = parseInt(q.slice(1), 10);
      const item = document.createElement('div');
      item.className = 'palette-item selected';
      item.innerHTML = `<span>${Number.isFinite(line) ? `Aller à la ligne ${line}` : 'Tapez un numéro de ligne…'}</span>`;
      item.onclick = () => {
        if (Number.isFinite(line) && monacoEditor) {
          monacoEditor.revealLineInCenter(line);
          monacoEditor.setPosition({ lineNumber: line, column: 1 });
          monacoEditor.focus();
        }
        closeOverlays();
      };
      list.appendChild(item);
      return;
    }

    const term = (q.startsWith('>') ? q.slice(1) : q).trim().toLowerCase();
    const items = COMMANDS.filter((c) => c.label.toLowerCase().includes(term));
    items.forEach((cmd, i) => {
      const row = document.createElement('div');
      row.className = `palette-item${i === 0 ? ' selected' : ''}`;
      row.innerHTML = `<span>${escapeHtml(cmd.label)}</span><span class="palette-shortcut">${escapeHtml(cmd.shortcut)}</span>`;
      row.onclick = () => { closeOverlays(); cmd.action(); };
      list.appendChild(row);
    });
  }

  function showContextMenu(anchorEl, items) {
    const rect = anchorEl.getBoundingClientRect();
    const menu = document.getElementById('context-menu');
    menu.innerHTML = '';
    items.forEach((it) => {
      if (it.sep) {
        const separator = document.createElement('div');
        separator.className = 'context-sep';
        separator.setAttribute('role', 'separator');
        menu.appendChild(separator);
        return;
      }
      const row = document.createElement('button');
      row.type = 'button';
      row.className = 'context-item';
      row.setAttribute('role', 'menuitem');
      row.innerHTML = `<span>${escapeHtml(it.label)}</span><span class="palette-shortcut">${escapeHtml(it.shortcut || '')}</span>`;
      row.onclick = async () => {
        closeOverlays();
        try {
          await it.action();
        } catch (err) {
          const message = err?.message || String(err);
          console.error(`[Menu ${it.label}]`, err);
          appendLog('output-log', `[Menu] ${it.label} : ${message}\n`);
          activateBottomTab('output');
        }
      };
      menu.appendChild(row);
    });

    // Afficher d'abord invisible pour mesurer la taille réelle
    menu.style.visibility = 'hidden';
    menu.style.left = '0px';
    menu.style.top = '0px';
    document.getElementById('overlay-backdrop').classList.add('visible');
    menu.classList.add('visible');

    // Calculer la position après rendu
    requestAnimationFrame(() => {
      const mw = menu.offsetWidth;
      const mh = menu.offsetHeight;
      const vw = window.innerWidth;
      const vh = window.innerHeight;
      let left = rect.left;
      let top = rect.bottom + 2;
      if (left + mw > vw - 8) left = Math.max(8, vw - mw - 8);
      if (top + mh > vh - 8) top = Math.max(8, rect.top - mh - 2);
      menu.style.left = `${left}px`;
      menu.style.top = `${top}px`;
      menu.style.visibility = 'visible';
    });
  }

  async function toggleExamMode() {
    const res = await invoke('exam/toggle');
    state.examMode = !!res.examMode;
    const btn = document.getElementById('st-exam');
    btn.classList.toggle('exam-active', state.examMode);
    document.getElementById('st-exam-label').textContent = state.examMode ? 'MODE EXAMEN ACTIF' : 'Normal';
  }

  function appendLog(id, text) {
    const el = document.getElementById(id);
    el.textContent += text;
    el.scrollTop = el.scrollHeight;
  }

  function escapeHtml(s) {
    return String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }

  // ==================== RESIZERS & WINDOW DRAG ====================
  function setupResizers() {
    const sideRes = document.getElementById('sidebar-resizer');
    const sidebar = document.getElementById('sidebar');
    sideRes.addEventListener('mousedown', (e) => {
      e.preventDefault();
      sideRes.classList.add('dragging');
      const onMove = (ev) => {
        const w = Math.max(170, Math.min(560, ev.clientX - 48));
        sidebar.style.width = `${w}px`;
      };
      const onUp = () => {
        sideRes.classList.remove('dragging');
        window.removeEventListener('mousemove', onMove);
        window.removeEventListener('mouseup', onUp);
      };
      window.addEventListener('mousemove', onMove);
      window.addEventListener('mouseup', onUp);
    });

    const panRes = document.getElementById('panel-resizer');
    const panel = document.getElementById('bottom-panel');
    panRes.addEventListener('mousedown', (e) => {
      e.preventDefault();
      panRes.classList.add('dragging');
      const onMove = (ev) => {
        const h = Math.max(110, Math.min(window.innerHeight * 0.65, window.innerHeight - 22 - ev.clientY));
        panel.style.height = `${h}px`;
      };
      const onUp = () => {
        panRes.classList.remove('dragging');
        window.removeEventListener('mousemove', onMove);
        window.removeEventListener('mouseup', onUp);
      };
      window.addEventListener('mousemove', onMove);
      window.addEventListener('mouseup', onUp);
    });

    const titlebar = document.getElementById('titlebar');
    titlebar.addEventListener('mousedown', (e) => {
      if (e.target.closest('button, .command-center-box')) return;
      if (e.detail === 2) invoke('window/maximize');
      else invoke('window/drag');
    });
  }

  let shortcutsRegistered = false;
  function registerGlobalShortcuts() {
    if (shortcutsRegistered) return;
    shortcutsRegistered = true;

    // Capture est volontaire : Monaco peut arrêter la propagation au niveau de
    // son éditeur. Les raccourcis du workbench doivent rester disponibles quel
    // que soit le contrôle actuellement sélectionné.
    document.addEventListener('keydown', async (e) => {
      const key = e.key.toLowerCase();
      const run = (action) => { e.preventDefault(); action(); };
      const active = getActiveTab();

      if (e.ctrlKey && e.shiftKey && key === 'p') return run(() => openPalette('>'));
      if (e.ctrlKey && e.shiftKey && key === 'b') return run(() => runProject(true));
      if (e.ctrlKey && e.shiftKey && key === 'e') return run(() => activateActivity('explorer'));
      if (e.ctrlKey && e.shiftKey && key === 'f') return run(() => activateActivity('search'));
      if (e.ctrlKey && e.shiftKey && key === 'g') return run(() => activateActivity('git'));
      if (e.ctrlKey && e.shiftKey && key === 'x') return run(() => activateActivity('extensions'));
      if (e.ctrlKey && e.altKey && key === 's') return run(() => saveAllOpenTabs());
      if (e.ctrlKey && e.altKey && key === 'i') return run(() => activateActivity('ai'));
      if (e.ctrlKey && key === 'p') return run(() => openPalette(''));
      if (e.ctrlKey && key === 'o') return run(async () => { const file = await invoke('workspace/pickFile'); if (file) openOrFocusTab(file); });
      if (e.ctrlKey && key === 'n') return run(() => openOrFocusTab({ name: 'sans-titre.txt', content: '' }));
      if (e.ctrlKey && e.shiftKey && key === 's') return run(async () => { const tab = getActiveTab(); if (!tab) return; tab.path = null; await saveActiveTab(); });
      if (e.ctrlKey && key === 's') return run(() => saveActiveTab());
      if (e.ctrlKey && key === 'w') return run(() => { if (state.activeTabId) closeTab(state.activeTabId); });
      if (e.ctrlKey && key === 'b') return run(() => setSidebarVisible(!state.sidebarVisible));
      if (e.ctrlKey && key === 'j') return run(() => setPanelVisible(!state.panelVisible));
      if (e.ctrlKey && !e.altKey && !e.shiftKey && (key === 'ù' || key === '%' || ['Backquote', 'IntlBackslash', 'Quote'].includes(e.code))) {
        return run(() => {
          const opening = !state.panelVisible;
          setPanelVisible(opening);
          if (opening) {
            activateBottomTab('terminal');
            document.getElementById('terminal-input')?.focus();
          }
        });
      }
      if (e.ctrlKey && key === ',') return run(() => openSettingsModal());
      if (e.ctrlKey && key === 'g') return run(() => openPalette(':'));
      if (e.ctrlKey && key === '/') return run(() => monacoEditor?.trigger('', 'editor.action.commentLine'));
      if (e.ctrlKey && key === 'f') return run(() => monacoEditor?.trigger('', 'actions.find'));
      if (e.ctrlKey && key === 'h') return run(() => monacoEditor?.trigger('', 'editor.action.startFindReplaceAction'));
      if (e.altKey && key === 'z') return run(() => { state.wordWrap = !state.wordWrap; monacoEditor?.updateOptions({ wordWrap: state.wordWrap ? 'on' : 'off' }); });
      if (e.shiftKey && e.altKey && key === 'f') return run(() => formatActiveDocument());
      if (e.key === 'F2') return run(() => renameActiveSymbol());
      if (e.key === 'F5') return run(() => runProject(false));
      if (e.key === 'F9' && monacoEditor?.getPosition()) return run(() => toggleBreakpointAtLine(monacoEditor.getPosition().lineNumber));
      if (e.key === 'Escape') return run(() => closeOverlays());

      // Garde la variable active utile pour les débogueurs sans modifier les
      // touches de saisie ordinaires de Monaco ou du terminal.
      void active;
    }, true);
  }

  // ==================== BOOTSTRAP ====================
  async function bootstrap() {
    // Afficher immédiatement la page d'accueil (avant tout appel réseau)
    showStage('welcome');

    // Vérifier que le pont WebView2 est disponible
    if (!window.chrome?.webview) {
      document.body.innerHTML = `
        <div style="color:#f14c4c;padding:60px 80px;font-family:'Segoe UI',sans-serif;background:#1e1e1e;height:100vh;box-sizing:border-box;">
          <h2 style="margin:0 0 12px;">⚠ KEYCE CODE — Pont WebView2 non détecté</h2>
          <p>Lancez l'application via <code>dotnet run</code> ou <code>dotnet run --project KeyceCode.csproj</code>.</p>
          <p style="color:#888;font-size:13px;">Cette page ne peut pas fonctionner dans un navigateur web ordinaire.</p>
        </div>`;
      return;
    }

    // Les menus et raccourcis ne dépendent pas de la restauration d'un ancien
    // projet. Ils restent donc disponibles même si ce projet a été supprimé,
    // déplacé ou contient une erreur d'accès.
    registerGlobalShortcuts();

    // Brancher immédiatement les menus : leur disponibilité ne dépend pas
    // du chargement du workspace, de Monaco ou de l'initialisation des vues.
    document.querySelectorAll('.menu-trigger').forEach((btn) => {
      btn.onclick = () => {
        const m = btn.dataset.menu;
        const map = {
          file: [
            { label: 'Nouveau fichier', shortcut: 'Ctrl+N', action: () => openOrFocusTab({ name: 'sans-titre.txt', content: '' }) },
            { label: 'Nouveau projet C#…', action: async () => { const name = prompt('Nom du projet C# :', 'MonProjet'); if (!name) return; const r = await invoke('workspace/newCSharpProject', { name }); if (r?.workspace) applyWorkspaceLoaded(r); } },
            { label: 'Ouvrir un fichier…', shortcut: 'Ctrl+O', action: async () => { const f = await invoke('workspace/pickFile'); if (f) openOrFocusTab(f); } },
            { label: 'Ouvrir un dossier…', action: openFolderDialog },
            { label: 'Effacer les projets récents', action: () => invoke('workspace/clearRecent') },
            { sep: true },
            { label: 'Enregistrer', shortcut: 'Ctrl+S', action: saveActiveTab },
            { label: 'Enregistrer tout', shortcut: 'Ctrl+Alt+S', action: saveAllOpenTabs },
            { label: 'Enregistrer sous…', action: async () => { const t = getActiveTab(); if (!t) return; t.path = null; await saveActiveTab(); } },
            { label: state.autoSave ? '✓ Enregistrement automatique' : 'Enregistrement automatique', action: () => { state.autoSave = !state.autoSave; invoke('settings/update', { autoSave: state.autoSave }); } },
            { sep: true },
            { label: 'Fermer l’onglet', shortcut: 'Ctrl+W', action: () => { if (state.activeTabId) closeTab(state.activeTabId); } },
            { label: 'Fermer tous les onglets', action: closeAllTabs },
            { label: 'Quitter', action: () => invoke('window/close') }
          ],
          edit: [
            { label: 'Annuler', shortcut: 'Ctrl+Z', action: () => monacoEditor?.trigger('', 'undo') },
            { label: 'Rétablir', shortcut: 'Ctrl+Y', action: () => monacoEditor?.trigger('', 'redo') },
            { label: 'Commenter / décommenter', shortcut: 'Ctrl+/', action: () => monacoEditor?.trigger('', 'editor.action.commentLine') },
            { sep: true },
            { label: 'Rechercher…', shortcut: 'Ctrl+F', action: () => monacoEditor?.trigger('', 'actions.find') },
            { label: 'Remplacer…', shortcut: 'Ctrl+H', action: () => monacoEditor?.trigger('', 'editor.action.startFindReplaceAction') },
            { label: 'Aller à la ligne…', shortcut: 'Ctrl+G', action: () => openPalette(':') },
            { label: 'Aller au symbole…', shortcut: 'Ctrl+Shift+O', action: () => openPalette('@') },
            { sep: true },
            { label: 'Renommer le symbole', shortcut: 'F2', action: renameActiveSymbol },
            { label: 'Trouver les références', shortcut: 'Shift+F12', action: findSymbolReferences },
            { label: 'Formater le document (C#)', shortcut: 'Shift+Alt+F', action: formatActiveDocument },
            { label: 'Rechercher dans les fichiers', shortcut: 'Ctrl+Shift+F', action: () => activateActivity('search') }
          ],
          view: [
            { label: 'Palette de commandes…', shortcut: 'Ctrl+Shift+P', action: () => openPalette('>') },
            { label: 'Page d’accueil', action: () => { state.activeTabId = null; renderTabs(); showStage('welcome'); } },
            { sep: true },
            { label: 'Thème sombre', action: () => applyTheme('Dark') },
            { label: 'Thème clair', action: () => applyTheme('Light') },
            { sep: true },
            { label: 'Barre latérale', shortcut: 'Ctrl+B', action: () => setSidebarVisible(!state.sidebarVisible) },
            { label: 'Panneau inférieur', shortcut: 'Ctrl+J', action: () => setPanelVisible(!state.panelVisible) },
            { label: 'Terminal intégré', shortcut: 'Ctrl+ù', action: () => { activateBottomTab('terminal'); document.getElementById('terminal-input')?.focus(); } },
            { label: 'Problèmes (diagnostics)', action: () => activateBottomTab('problems') },
            { sep: true },
            { label: 'Paramètres…', shortcut: 'Ctrl+,', action: openSettingsModal },
            { label: 'Augmenter la taille du texte', action: () => adjustFontSize(1) },
            { label: 'Réduire la taille du texte', action: () => adjustFontSize(-1) },
            { label: 'Retour à la ligne', shortcut: 'Alt+Z', action: () => { state.wordWrap = !state.wordWrap; monacoEditor?.updateOptions({ wordWrap: state.wordWrap ? 'on' : 'off' }); } }
          ],
          run: [
            { label: 'Lancer le projet', shortcut: 'F5', action: () => runProject(false) },
            { label: 'Compiler le projet', shortcut: 'Ctrl+Shift+B', action: () => runProject(true) },
            { label: 'Exécuter le fichier actif', action: () => runActiveFile(false) },
            { label: 'Analyser le code (Roslyn)', action: analyzeActiveCode },
            { label: 'Lancer les tests du projet', action: runWorkspaceTests },
            { label: 'Aperçu HTML / CSS / Markdown', action: openPreview },
            { sep: true },
            { label: 'Ajouter/retirer point d’arrêt', shortcut: 'F9', action: () => { if (monacoEditor?.getPosition()) toggleBreakpointAtLine(monacoEditor.getPosition().lineNumber); } },
            { label: 'Démarrer le débogage (vsdbg)', action: startDebuggingSession },
            { label: 'Arrêter l’exécution', action: () => invoke('run/stop') },
            { label: 'Envoyer une saisie (stdin)…', action: async () => { const text = prompt('Saisie à envoyer au programme :'); if (text !== null) await invoke('run/sendInput', { text }); } }
          ],
          git: [
            { label: 'Actualiser l’état', action: refreshGit },
            { label: 'Afficher le diff complet', action: async () => { const d = await invoke('git/diffAll', { staged: false }); activateBottomTab('output'); document.getElementById('output-log').textContent = d.diff || 'Aucune différence.'; } },
            { label: 'Afficher l’historique', action: showGitHistory },
            { sep: true },
            { label: 'Récupérer (fetch)', action: async () => { await invoke('git/fetch'); refreshGit(); } },
            { label: 'Tirer (pull)', action: async () => { await invoke('git/pull'); refreshGit(); } },
            { label: 'Envoyer (push)', action: async () => { await invoke('git/push'); refreshGit(); } },
            { label: 'Mettre de côté (stash)', action: async () => { await invoke('git/stash'); refreshGit(); } },
            { label: 'Restaurer le stash', action: async () => { await invoke('git/stashPop'); refreshGit(); } },
            { sep: true },
            { label: 'Créer une branche…', action: async () => { const name = prompt('Nom de la nouvelle branche :'); if (name) { await invoke('git/createBranch', { name }); refreshGit(); } } },
            { label: 'Fusionner une branche…', action: async () => { const branch = prompt('Branche à fusionner dans la branche courante :'); if (branch) { await invoke('git/merge', { branch }); refreshGit(); } } },
            { label: 'Rebaser sur une branche…', action: async () => { const branch = prompt('Branche de référence :'); if (branch) { await invoke('git/rebase', { branch }); refreshGit(); } } },
            { label: 'Connecter GitHub…', action: connectGitHub }
          ],
          ai: [
            { label: 'Ouvrir l’assistant IA', shortcut: 'Ctrl+Alt+I', action: () => activateActivity('ai') },
            { label: 'Configurer Gemini / Groq / Ollama…', action: openAiConfigModal },
            { sep: true },
            { label: 'Agent : proposer une modification', action: () => { activateActivity('ai'); document.getElementById('ai-mode-agent').click(); } },
            { label: 'Agent : annuler la dernière modification', action: () => invoke('ai/restorePlan') }
          ],
          extensions: [
            { label: 'Afficher les extensions', action: () => activateActivity('extensions') },
            { label: 'Ouvrir le dossier des extensions', action: () => invoke('extensions/openFolder') }
          ],
          pedagogy: [
            { label: state.learningMode ? '✓ Mode Apprentissage actif' : 'Activer le Mode Apprentissage', action: toggleLearningMode },
            { label: state.examMode ? '✓ Mode Examen actif' : 'Activer le Mode Examen', action: toggleExamMode },
            { label: 'Consulter les indices d’erreurs', action: () => activateBottomTab('hints') }
          ],
          help: [
            { label: 'Page d’accueil', action: () => { state.activeTabId = null; renderTabs(); showStage('welcome'); } },
            { label: 'Registre des outils installés…', action: showInstalledTools },
            { label: 'À propos de KEYCE CODE', action: () => alert('KEYCE CODE v1.0.0\nÉditeur pédagogique .NET 10 + WebView2 + Monaco Editor') }
          ]
        };
        showContextMenu(btn, map[m] || []);
      };
    });



    setupResizers();

    try {
      await initMonaco();
    } catch (err) {
      console.error('[Monaco] Erreur d\'initialisation:', err);
    }

    onEvent('terminal/output', (d) => appendLog('terminal-log', d.text));
    onEvent('output/append', (d) => appendLog('output-log', d.text));
    onEvent('debug/output', (d) => appendLog('output-log', d.text));
    onEvent('debug/snapshot', (snap) => {
      const varsEl = document.getElementById('debug-variables-list');
      const stackEl = document.getElementById('debug-stack-list');
      if (varsEl) {
        varsEl.innerHTML = (snap.variables || []).length
          ? snap.variables.map((v) => `<div><strong>${escapeHtml(v.name)}</strong> = ${escapeHtml(v.value)}</div>`).join('')
          : 'Aucune variable locale.';
      }
      if (stackEl) {
        stackEl.innerHTML = (snap.frames || []).length
          ? snap.frames.map((f) => `<div>${escapeHtml(f.name)} <span style="color:var(--text-muted)">(${f.line})</span></div>`).join('')
          : '—';
      }
    });

    let init;
    try {
      init = await invoke('app/init');
    } catch (err) {
      // Pont OK mais app/init a échoué — afficher l'erreur dans le terminal
      console.error('[app/init] Erreur:', err);
      appendLog('output-log', `[KEYCE CODE] Erreur d'initialisation : ${err.message}\n`);
      activateBottomTab('output');
      // Continuer avec des valeurs par défaut
      init = { settings: {}, recentProjects: [], gitHubAccounts: [] };
    }
    state.theme = init.settings?.theme || 'Dark';
    state.editorFontSize = init.settings?.editorFontSize || 13;
    state.tabSize = init.settings?.tabSize || 4;
    state.wordWrap = !!init.settings?.wordWrap;
    state.autoSave = !!init.settings?.autoSave;
    state.autoSaveDelaySeconds = init.settings?.autoSaveDelaySeconds || 60;
    state.formatOnSave = !!init.settings?.formatOnSave;
    state.ollamaModel = init.settings?.ollamaModel || 'qwen2.5:3b';
    state.examMode = !!init.settings?.examMode;
    state.learningMode = !!init.settings?.learningMode;
    state.showWelcome = init.settings?.showWelcomeOnStartup !== false;
    state.recentProjects = init.recentProjects || [];
    state.gitHubAccounts = init.gitHubAccounts || [];

    if (state.monacoReady && monacoEditor) {
      monacoEditor.updateOptions({ fontSize: state.editorFontSize, tabSize: state.tabSize });
    }
    document.getElementById('st-spaces').textContent = `Espaces: ${state.tabSize}`;
    if (state.learningMode) {
      document.getElementById('st-learning').classList.add('learning-active');
      document.getElementById('st-learning-label').textContent = 'Apprentissage: ON';
    }

    applyTheme(state.theme);
    setSidebarVisible(init.settings.workbenchSidebarVisible !== false);
    setPanelVisible(init.settings.workbenchPanelVisible !== false);
    if (state.examMode) {
      document.getElementById('st-exam').classList.add('exam-active');
      document.getElementById('st-exam-label').textContent = 'MODE EXAMEN ACTIF';
    }

    const recentsEl = document.getElementById('welcome-recents');
    if (state.recentProjects.length) {
      state.recentProjects.forEach((p) => {
        const b = document.createElement('button');
        b.className = 'welcome-link';
        b.innerHTML = `<span class="codicon codicon-folder"></span> ${escapeHtml(p)}`;
        b.onclick = () => openFolderPath(p);
        recentsEl.appendChild(b);
      });
    } else {
      recentsEl.innerHTML = '<span style="color:var(--text-muted);font-size:12.5px;">Aucun projet récent.</span>';
    }

    if (init.workspace) {
      try {
        const tree = await invoke('workspace/listTree', { path: init.workspace });
        applyWorkspaceLoaded({ workspace: init.workspace, workspaceName: init.workspaceName, tree });
      } catch (err) {
        console.error('[workspace/restore] Erreur:', err);
        appendLog('output-log', `[Workspace] Impossible de restaurer le projet précédent : ${err.message}\n`);
        state.workspace = null;
        state.workspaceName = null;
        showStage('welcome');
      }
    } else {
      // Pas de workspace ouvert → page d'accueil
      showStage('welcome');
    }

    // Restaurer la session après le workspace : chaque fichier est relu afin
    // d'éviter d'afficher une version devenue obsolète sur disque.
    for (const path of init.settings?.openFiles || []) {
      try {
        const file = await invoke('file/read', { path });
        if (file) openOrFocusTab(file);
      } catch { /* un fichier supprimé ne bloque pas le démarrage */ }
    }

    // Wire UI buttons
    document.getElementById('win-min').onclick = () => invoke('window/minimize');
    document.getElementById('win-max').onclick = () => invoke('window/maximize');
    document.getElementById('win-close').onclick = () => invoke('window/close');
    document.getElementById('btn-toggle-sidebar').onclick = () => setSidebarVisible(!state.sidebarVisible);
    document.getElementById('btn-toggle-panel').onclick = () => setPanelVisible(!state.panelVisible);
    document.getElementById('btn-toggle-theme').onclick = () => applyTheme(state.theme === 'Dark' ? 'Light' : 'Dark');
    document.getElementById('command-center-trigger').onclick = () => openPalette('>');
    document.getElementById('overlay-backdrop').onclick = closeOverlays;

    document.querySelectorAll('.activity-item[data-activity]').forEach((el) => {
      el.onclick = () => activateActivity(el.dataset.activity);
    });
    document.querySelectorAll('.panel-tab').forEach((el) => {
      el.onclick = () => activateBottomTab(el.dataset.panel);
    });

    // Cette action n'existe que dans l'état « aucun dossier ouvert ».
    // L'explorateur est reconstruit dès qu'un workspace est restauré, donc le
    // bouton peut déjà avoir disparu ici.  Ne jamais interrompre le reste du
    // branchement des commandes pour ce seul bouton conditionnel.
    document.getElementById('btn-open-folder-side')?.addEventListener('click', openFolderDialog);
    document.getElementById('btn-refresh-tree').onclick = refreshTree;
    document.getElementById('btn-new-file').onclick = async () => {
      const name = prompt('Nom du nouveau fichier :', 'nouveau.cs');
      if (!name) return;
      const f = await invoke('workspace/newFile', { name });
      openOrFocusTab(f);
      refreshTree();
    };
    document.getElementById('btn-new-folder').onclick = async () => {
      const name = prompt('Nom du nouveau dossier :', 'NouveauDossier');
      if (!name) return;
      await invoke('workspace/newFolder', { name });
      refreshTree();
    };

    document.getElementById('w-new-file').onclick = () => openOrFocusTab({ name: 'sans-titre.txt', content: '' });
    document.getElementById('w-open-file').onclick = async () => { const f = await invoke('workspace/pickFile'); if (f) openOrFocusTab(f); };
    document.getElementById('w-open-folder').onclick = openFolderDialog;
    document.getElementById('w-github').onclick = connectGitHub;
    document.getElementById('w-card-palette').onclick = () => openPalette('>');
    document.getElementById('w-card-terminal').onclick = () => activateBottomTab('terminal');
    document.getElementById('w-card-exam').onclick = toggleExamMode;
    document.getElementById('chk-welcome-startup').checked = state.showWelcome;
    document.getElementById('chk-welcome-startup').onchange = (e) => {
      state.showWelcome = e.target.checked;
      invoke('settings/update', { showWelcomeOnStartup: state.showWelcome });
    };

    document.getElementById('btn-tab-welcome').onclick = () => { state.activeTabId = null; renderTabs(); showStage('welcome'); };
    document.getElementById('btn-tab-run').onclick = () => runProject(false);
    document.getElementById('btn-tab-build').onclick = () => runProject(true);
    document.getElementById('btn-tab-analyze').onclick = analyzeActiveCode;
    document.getElementById('btn-tab-tests').onclick = runWorkspaceTests;
    document.getElementById('btn-tab-preview').onclick = openPreview;
    document.getElementById('st-learning').onclick = toggleLearningMode;
    document.getElementById('st-spaces').onclick = (e) => {
      showContextMenu(e.currentTarget, [2, 4, 8].map((n) => ({ label: `Tabulations : ${n} espaces`, action: () => setTabSize(n) })));
    };
    document.getElementById('st-branch').onclick = async (e) => {
      const anchor = e.currentTarget;
      // Give immediate feedback and show the Git view before waiting for the
      // bridge. Otherwise a slow Git process makes this status-bar control
      // look like it did not react to the click.
      activateActivity('git');
      showContextMenu(anchor, [{ label: 'Chargement des branches Git…', action: () => {} }]);
      try {
        const branches = await invoke('git/branches');
        if (!branches?.length) {
          showContextMenu(anchor, [
            { label: state.workspace ? 'Aucune branche trouvée dans ce dépôt' : 'Ouvrez un dossier de projet', action: () => {} },
            { sep: true },
            { label: 'Afficher le contrôle de code source', action: () => activateActivity('git') }
          ]);
          return;
        }
        showContextMenu(anchor, [
          ...branches.map((b) => ({
            label: `${b.isCurrent ? '✓ ' : ''}${b.name}`,
            action: async () => { await invoke('git/checkout', { name: b.name }); refreshGit(); }
          })),
          { sep: true },
          { label: 'Ouvrir le contrôle de code source', action: () => {
            if (state.activeActivity !== 'git' || !state.sidebarVisible) activateActivity('git');
            else refreshGit();
          } }
        ]);
      } catch (err) {
        appendLog('output-log', `[Git] Impossible de charger les branches : ${err.message}\n`);
        showContextMenu(anchor, [
          { label: 'Impossible de charger les branches', action: () => {} },
          { label: 'Afficher le détail dans Sortie', action: () => activateBottomTab('output') }
        ]);
      }
    };
    document.getElementById('btn-close-aiconfig').onclick = closeOverlays;
    document.getElementById('btn-cancel-aiconfig').onclick = closeOverlays;
    document.getElementById('btn-save-aiconfig').onclick = async () => {
      const saveButton = document.getElementById('btn-save-aiconfig');
      const status = document.getElementById('ai-config-status');
      const payload = {
        ollamaEndpoint: document.getElementById('ai-cfg-oep').value.trim(),
        ollamaModel: document.getElementById('ai-cfg-omodel').value.trim(),
        aiProviderPreference: document.getElementById('ai-cfg-provider').value,
        geminiModel: document.getElementById('ai-cfg-gmodel').value.trim(),
        groqModel: document.getElementById('ai-cfg-qmodel').value.trim()
      };
      const g1 = document.getElementById('ai-cfg-g1').value; if (g1) payload.geminiKey1 = g1;
      const g2 = document.getElementById('ai-cfg-g2').value; if (g2) payload.geminiKey2 = g2;
      const q1 = document.getElementById('ai-cfg-q1').value; if (q1) payload.groqKey1 = q1;
      const q2 = document.getElementById('ai-cfg-q2').value; if (q2) payload.groqKey2 = q2;
      saveButton.disabled = true;
      status.textContent = 'Enregistrement de la configuration…';
      try {
        await invoke('ai/saveConfig', payload);
        const saved = await invoke('ai/getConfig');
        for (const [id, configured, hint] of [
          ['ai-cfg-g1', saved.hasGemini1, 'AIza...'],
          ['ai-cfg-g2', saved.hasGemini2, 'AIza...'],
          ['ai-cfg-q1', saved.hasGroq1, 'gsk_...'],
          ['ai-cfg-q2', saved.hasGroq2, 'gsk_...']
        ]) {
          const input = document.getElementById(id);
          input.value = '';
          input.placeholder = configured ? '•••••• (clé enregistrée)' : hint;
        }
        status.textContent = 'Configuration enregistrée. Les clés sont chiffrées et masquées ; le champ vide les conserve.';
      } catch (err) {
        status.textContent = `Échec de l’enregistrement : ${err.message}`;
      } finally {
        saveButton.disabled = false;
      }
    };
    document.getElementById('btn-close-preview').onclick = closeOverlays;
    document.getElementById('btn-side-run').onclick = () => runProject(false);
    document.getElementById('btn-side-build').onclick = () => runProject(true);
    document.getElementById('btn-side-tests').onclick = runWorkspaceTests;
    document.getElementById('btn-side-debug').onclick = startDebuggingSession;
    document.getElementById('btn-side-stop').onclick = () => invoke('run/stop');
    document.getElementById('btn-show-tools').onclick = showInstalledTools;
    document.getElementById('btn-show-profiles').onclick = async (e) => {
      const res = await invoke('profiles/list');
      const items = (res?.profiles || []).map((pr) => ({
        label: `${pr.isActive ? '✓ ' : ''}${pr.name}`,
        action: async () => { await invoke('profiles/setActive', { name: pr.name }); appendLog('output-log', `Profil actif : ${pr.name}\n`); }
      }));
      if (!items.length) { appendLog('output-log', 'Aucun profil dans ce workspace (.keyce/profiles.json).\n'); activateBottomTab('output'); return; }
      showContextMenu(e.currentTarget, items);
    };
    document.getElementById('btn-show-tasks').onclick = async (e) => {
      const tasks = await invoke('tasks/list');
      if (!tasks?.length) { appendLog('output-log', 'Aucune tâche configurée (.keyce/tasks.json).\n'); activateBottomTab('output'); return; }
      showContextMenu(e.currentTarget, tasks.map((t) => ({
        label: t.label || t.id,
        action: async () => { activateBottomTab('output'); await invoke('tasks/run', { id: t.id }); }
      })));
    };
    document.getElementById('dbg-continue').onclick = () => invoke('debug/continue');
    document.getElementById('dbg-over').onclick = () => invoke('debug/stepOver');
    document.getElementById('dbg-into').onclick = () => invoke('debug/stepInto');
    document.getElementById('dbg-out').onclick = () => invoke('debug/stepOut');
    document.getElementById('dbg-stop').onclick = async () => {
      await invoke('debug/stop');
      await refreshDebugStatus();
    };
    document.getElementById('btn-run-search').onclick = runWorkspaceSearch;
    document.getElementById('btn-run-replace').onclick = async () => {
      const query = document.getElementById('search-query').value;
      const replacement = document.getElementById('replace-query').value;
      const caseSensitive = document.getElementById('opt-case').classList.contains('active');
      const regex = document.getElementById('opt-regex').classList.contains('active');
      if (!query) return;
      const res = await invoke('search/replaceAll', { query, replacement, caseSensitive, regex });
      appendLog('output-log', `Remplacement terminé : ${res.occurrences} occurrence(s) dans ${res.files} fichier(s).\n`);
      runWorkspaceSearch();
    };
    document.getElementById('opt-case').onclick = (e) => e.target.classList.toggle('active');
    document.getElementById('opt-regex').onclick = (e) => e.target.classList.toggle('active');

    document.getElementById('btn-git-refresh').onclick = refreshGit;
    document.getElementById('btn-git-history').onclick = showGitHistory;
    const commitButton = document.getElementById('btn-git-commit');
    const commitMessage = document.getElementById('git-commit-msg');
    const commitStatus = document.getElementById('git-commit-status');
    const setCommitStatus = (message, kind = '') => {
      commitStatus.textContent = message;
      commitStatus.className = `git-commit-status${kind ? ` ${kind}` : ''}`;
    };
    const commitChanges = async () => {
      if (commitButton.disabled) return;
      const message = commitMessage.value.trim();
      if (!message) {
        setCommitStatus('Écris un message de commit avant de valider.', 'error');
        commitMessage.focus();
        return;
      }

      commitButton.disabled = true;
      try {
        const status = await invoke('git/status');
        const files = status.files || [];
        if (!files.length) {
          setCommitStatus('Aucun changement à valider.', 'error');
          return;
        }

        // Smart commit: when nothing was staged individually, include all
        // visible working-tree changes. If the user staged selected files,
        // preserve that selection and leave the remaining changes untouched.
        const hasStagedFiles = files.some(file => file.staged);
        if (!hasStagedFiles) {
          setCommitStatus('Indexation des changements…');
          await invoke('git/stage', { path: '.' });
        }

        setCommitStatus('Création du commit local…');
        const result = await invoke('git/commit', { message });
        commitMessage.value = '';
        await refreshGit();
        setCommitStatus(`Commit local créé sur ${result.branch || status.branch}. Utilise ↑ pour l’envoyer sur GitHub.`, 'success');
      } catch (err) {
        setCommitStatus(`Commit impossible : ${err.message}`, 'error');
      } finally {
        commitButton.disabled = false;
      }
    };
    commitButton.onclick = commitChanges;
    commitMessage.addEventListener('keydown', (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') {
        e.preventDefault();
        commitChanges();
      }
    });
    const pullButton = document.getElementById('btn-git-pull');
    const pushButton = document.getElementById('btn-git-push');
    const runGitRemoteAction = async (button, operation, label, successMessage) => {
      if (button.disabled) return;
      button.disabled = true;
      setCommitStatus(`${label} en cours…`);
      try {
        const result = await invoke(`git/${operation}`, {}, 120000);
        await refreshGit();
        setCommitStatus(`${successMessage}${result.branch ? ` (${result.branch})` : ''}.`, 'success');
      } catch (err) {
        setCommitStatus(`${label} impossible : ${err.message}`, 'error');
      } finally {
        button.disabled = false;
      }
    };
    pullButton.title = 'Récupérer les commits de la branche distante';
    pushButton.title = 'Envoyer les commits locaux vers GitHub';
    pullButton.onclick = () => runGitRemoteAction(pullButton, 'pull', 'Pull', 'Pull terminé');
    pushButton.onclick = () => runGitRemoteAction(pushButton, 'push', 'Push', 'Push terminé');
    document.getElementById('btn-ext-refresh').onclick = refreshExtensions;
    document.getElementById('btn-ai-send').onclick = sendAiPrompt;
    document.getElementById('btn-ai-new').onclick = () => {
      aiConversation.length = 0;
      document.getElementById('ai-messages').innerHTML = '<div class="ai-msg assistant"><div class="ai-meta">KEYCE IA</div>Nouvelle conversation. Pose-moi une question sur le fichier ouvert.</div>';
      document.getElementById('ai-agent-actions').style.display = 'none';
    };
    document.getElementById('ai-mode-chat').onclick = () => {
      state.aiMode = 'chat';
      document.getElementById('ai-mode-chat').classList.add('active');
      document.getElementById('ai-mode-agent').classList.remove('active');
      document.getElementById('ai-agent-actions').style.display = 'none';
    };
    document.getElementById('ai-mode-agent').onclick = () => {
      state.aiMode = 'agent';
      document.getElementById('ai-mode-agent').classList.add('active');
      document.getElementById('ai-mode-chat').classList.remove('active');
    };
    document.getElementById('btn-ai-apply').onclick = async () => {
      await invoke('ai/applyPlan');
      document.getElementById('ai-agent-actions').style.display = 'none';
      refreshTree();
    };
    document.getElementById('btn-ai-restore').onclick = async () => {
      await invoke('ai/restorePlan');
      refreshTree();
    };
    document.getElementById('btn-close-settings').onclick = closeOverlays;
    document.getElementById('btn-cancel-settings').onclick = closeOverlays;
    document.getElementById('btn-save-settings').onclick = async () => {
      const theme = document.getElementById('set-theme').value;
      const editorFontSize = parseInt(document.getElementById('set-fontsize').value, 10) || 13;
      const tabSize = parseInt(document.getElementById('set-tabsize').value, 10) || 4;
      const wordWrap = document.getElementById('set-wordwrap').checked;
      const autoSave = document.getElementById('set-autosave').checked;
      const autoSaveDelaySeconds = Math.max(10, parseInt(document.getElementById('set-autosave-delay').value, 10) || 60);
      const formatOnSave = document.getElementById('set-format-on-save').checked;
      const ollamaModel = document.getElementById('set-ollama-model').value.trim() || 'qwen2.5:3b';
      state.editorFontSize = editorFontSize;
      state.tabSize = tabSize;
      state.wordWrap = wordWrap;
      state.autoSave = autoSave;
      state.autoSaveDelaySeconds = autoSaveDelaySeconds;
      state.formatOnSave = formatOnSave;
      state.ollamaModel = ollamaModel;
      applyTheme(theme);
      monacoEditor?.updateOptions({ fontSize: editorFontSize, tabSize, wordWrap: wordWrap ? 'on' : 'off' });
      document.getElementById('st-spaces').textContent = `Espaces: ${tabSize}`;
      await invoke('settings/update', { theme, editorFontSize, tabSize, wordWrap, autoSave, autoSaveDelaySeconds, formatOnSave });
      closeOverlays();
    };
    document.getElementById('st-exam').onclick = toggleExamMode;
    document.getElementById('st-bell').onclick = (e) => showNotifications(e.currentTarget);
    document.getElementById('st-problems').onclick = () => activateBottomTab('problems');
    document.getElementById('btn-panel-close').onclick = () => setPanelVisible(false);
    document.getElementById('btn-panel-clear').onclick = () => { document.getElementById('terminal-log').textContent = ''; document.getElementById('output-log').textContent = ''; };
    document.getElementById('btn-terminal-stop').onclick = async () => {
      await invoke('terminal/stop');
      appendLog('terminal-log', '^C\n');
    };

    document.getElementById('terminal-profile').onchange = (e) => invoke('terminal/setProfile', { profile: e.target.value });
    document.getElementById('terminal-input').addEventListener('keydown', async (e) => {
      if (e.key !== 'Enter') return;
      const cmd = e.target.value;
      e.target.value = '';
      appendLog('terminal-log', `\n> ${cmd}\n`);
      try {
        const status = await invoke('terminal/status');
        updateTerminalWorkingDirectory(status.workingDirectory || state.workspace);
        if (status.isRunning) await invoke('terminal/sendInput', { text: cmd });
        else await invoke('terminal/exec', { command: cmd }, 0);
        const afterCommand = await invoke('terminal/status');
        updateTerminalWorkingDirectory(afterCommand.workingDirectory || state.workspace);
      } catch (err) {
        appendLog('terminal-log', `[Terminal] ${err.message}\n`);
      }
    });

    document.getElementById('btn-get-hint').onclick = async () => {
      const code = document.getElementById('hint-code-input').value.trim();
      const res = await invoke('learning/getHint', { code });
      document.getElementById('hint-result').textContent = res.hint;
    };

    document.getElementById('st-lang').onclick = (e) => {
      showContextMenu(e.currentTarget, Object.entries(LANG_LABELS).map(([k, label]) => ({
        label,
        action: () => {
          const tab = getActiveTab();
          if (!tab) return;
          tab.language = k;
          if (state.monacoReady && monacoEditor.getModel()) monaco.editor.setModelLanguage(monacoEditor.getModel(), k);
          document.getElementById('st-lang').textContent = `{ } ${label}`;
        }
      })));
    };

    document.getElementById('btn-gear-menu').onclick = (e) => {
      showContextMenu(e.currentTarget, [
        { label: 'Palette de commandes…', shortcut: 'Ctrl+Shift+P', action: () => openPalette('>') },
        { label: 'Paramètres…', shortcut: 'Ctrl+,', action: openSettingsModal },
        { label: 'Registre des outils installés…', action: showInstalledTools },
        { sep: true },
        { label: 'Thème Sombre (Dark Modern)', action: () => applyTheme('Dark') },
        { label: 'Thème Clair (Light Modern)', action: () => applyTheme('Light') },
        { sep: true },
        { label: state.examMode ? 'Désactiver Mode Examen' : 'Activer Mode Examen', action: toggleExamMode }
      ]);
    };

    document.getElementById('btn-account-menu').onclick = async (e) => {
      const anchor = e.currentTarget;
      showContextMenu(anchor, [{ label: 'Vérification du compte GitHub…', action: () => {} }]);
      let status;
      try {
        status = await invoke('github/status');
      } catch (err) {
        appendLog('output-log', `[GitHub] Impossible de vérifier le compte : ${err.message}\n`);
        showContextMenu(anchor, [{ label: 'Échec de la vérification GitHub', action: () => activateBottomTab('output') }]);
        return;
      }
      state.gitHubAccounts = status.accounts || [];
      const acc = state.gitHubAccounts[0];
      showContextMenu(anchor, status.error
        ? [{ label: 'Erreur GitHub : afficher le détail', action: () => {
            appendLog('output-log', `[GitHub] ${status.error}\n`);
            activateBottomTab('output');
          } }]
        : acc
        ? [
            { label: `Connecté : ${acc}`, action: () => {} },
            { label: 'Ajouter un compte GitHub…', action: () => connectGitHub(true) },
            { label: 'Se déconnecter de GitHub', action: async () => {
              const result = await invoke('github/logout', { login: acc });
              state.gitHubAccounts = result.accounts || [];
            } }
          ]
        : [{ label: status.available ? 'Se connecter à GitHub…' : 'Git Credential Manager indisponible', action: connectGitHub }]);
    };

    document.getElementById('palette-input').addEventListener('input', (e) => renderPaletteItems(e.target.value));
    document.getElementById('palette-input').addEventListener('keydown', (e) => {
      if (e.key === 'Escape') closeOverlays();
      if (e.key === 'Enter') document.querySelector('#palette-list .palette-item.selected')?.click();
    });

  }

  // Une erreur de démarrage ne doit jamais rendre tous les boutons inertes
  // sans explication : l'erreur reste visible dans Sortie et la console.
  bootstrap().catch((err) => {
    console.error('[KEYCE CODE] Erreur de démarrage de l’interface :', err);
    const output = document.getElementById('output-log');
    if (output) output.textContent += `[KEYCE CODE] Erreur interface : ${err.message || err}\n`;
  });
})();
