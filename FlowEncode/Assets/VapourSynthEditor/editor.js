const editorContainer = document.getElementById("editorContainer");
const colorScheme = window.matchMedia("(prefers-color-scheme: dark)");
const diagnosticsOwner = "vapoursynth-workspace";

let editorInstance = null;
let editorModel = null;
let suppressModelEvents = false;
let bufferTimer = 0;
let cursorTimer = 0;
let pendingDocumentText = "";
let pendingDocumentFilePath = "";
let currentDocumentPath = "";
let currentDocumentBinding = null;
let hostTheme = "";
let filterTemplates = [];
let videoSourceLoader = "";
let userSnippets = [];
let editorLanguage = "zh";
const filterTemplatesReady = fetch("./filter-templates.json")
    .then((response) => {
        if (!response.ok) throw new Error("Filter templates could not be loaded.");
        return response.json();
    })
    .then((templates) => { filterTemplates = templates; })
    .catch((error) => console.error(error));
const videoSourceLoaderReady = fetch("./python/video_source_loader.py")
    .then((response) => {
        if (!response.ok) throw new Error("Video source loader could not be loaded.");
        return response.text();
    })
    .then((source) => { videoSourceLoader = source.trimEnd(); })
    .catch((error) => console.error(error));
let languageFeatures = createEmptyLanguageFeatures();
let languageFeatureIndex = buildLanguageFeatureIndex(languageFeatures);
let nextLanguageRequestId = 1;
const pendingLanguageRequests = new Map();

function createEmptyLanguageFeatures() {
    return {
        isRuntimeReady: false,
        runtimeSummary: "",
        coreMembers: [],
        namespaces: [],
        vsConstants: [],
        videoNodeMembers: [],
        installedPackages: [],
        templateSymbols: []
    };
}

function postMessage(payload) {
    if (window.chrome?.webview) {
        window.chrome.webview.postMessage({
            ...payload,
            binding: currentDocumentBinding
        });
    }
}

function normalizeText(text) {
    return typeof text === "string" ? text : "";
}

function normalizeArray(value) {
    return Array.isArray(value) ? value : [];
}

function normalizeDocumentBinding(value) {
    if (!value
        || typeof value.paneId !== "string"
        || value.paneId.length === 0
        || typeof value.tabId !== "string"
        || value.tabId.length === 0
        || !Number.isSafeInteger(value.loadGeneration)
        || value.loadGeneration <= 0) {
        return null;
    }

    return Object.freeze({
        paneId: value.paneId,
        tabId: value.tabId,
        loadGeneration: value.loadGeneration
    });
}

function createCanceledError(message) {
    const error = new Error(message);
    error.name = "Canceled";
    return error;
}

function notifyLanguageRequestCancelled(requestId) {
    if (!requestId) {
        return;
    }

    postMessage({
        type: "languageCancel",
        requestId
    });
}

function cancelPendingLanguageRequests(message) {
    for (const [requestId, pendingRequest] of pendingLanguageRequests.entries()) {
        pendingLanguageRequests.delete(requestId);
        notifyLanguageRequestCancelled(requestId);
        pendingRequest.reject(createCanceledError(message));
    }
}

function requestLanguageFeature(method, payload, cancellationToken, options) {
    if (!window.chrome?.webview) {
        return Promise.reject(new Error("WebView host is unavailable."));
    }

    if (cancellationToken?.isCancellationRequested) {
        return Promise.reject(createCanceledError("Language request cancelled."));
    }

    const requestId = String(nextLanguageRequestId++);
    const timeoutMs = Number(options?.timeoutMs ?? 0);

    return new Promise((resolve, reject) => {
        let cancellationRegistration = null;
        let timeoutHandle = null;

        const complete = (callback) => {
            if (timeoutHandle !== null) {
                window.clearTimeout(timeoutHandle);
                timeoutHandle = null;
            }

            if (cancellationRegistration?.dispose) {
                cancellationRegistration.dispose();
            }

            callback();
        };

        pendingLanguageRequests.set(requestId, {
            resolve(result) {
                complete(() => resolve(result));
            },
            reject(error) {
                complete(() => reject(error));
            }
        });

        if (typeof cancellationToken?.onCancellationRequested === "function") {
            cancellationRegistration = cancellationToken.onCancellationRequested(() => {
                const pendingRequest = pendingLanguageRequests.get(requestId);
                if (!pendingRequest) {
                    return;
                }

                pendingLanguageRequests.delete(requestId);
                notifyLanguageRequestCancelled(requestId);
                pendingRequest.reject(createCanceledError("Language request cancelled."));
            });
        }

        if (timeoutMs > 0) {
            timeoutHandle = window.setTimeout(() => {
                const pendingRequest = pendingLanguageRequests.get(requestId);
                if (!pendingRequest) {
                    return;
                }

                pendingLanguageRequests.delete(requestId);
                notifyLanguageRequestCancelled(requestId);
                pendingRequest.resolve(options?.timeoutValue ?? null);
            }, timeoutMs);
        }

        postMessage({
            type: "languageRequest",
            requestId,
            method,
            ...payload
        });
    });
}

function resolveLanguageRequest(payload) {
    const requestId = normalizeText(payload?.requestId);
    if (!requestId) {
        return;
    }

    const pendingRequest = pendingLanguageRequests.get(requestId);
    if (!pendingRequest) {
        return;
    }

    pendingLanguageRequests.delete(requestId);

    if (payload?.success === false) {
        pendingRequest.reject(new Error(normalizeText(payload?.error) || "Language request failed."));
        return;
    }

    pendingRequest.resolve(payload?.result ?? null);
}

function buildLanguageRequestPayload(model, position, extraPayload) {
    return {
        filePath: currentDocumentPath,
        text: model.getValue(monaco.editor.EndOfLinePreference.LF),
        line: position.lineNumber,
        column: position.column,
        ...(extraPayload ?? {})
    };
}

function mapPythonCompletionKind(kind) {
    switch ((kind ?? "").toLowerCase()) {
        case "method":
            return monaco.languages.CompletionItemKind.Method;
        case "function":
            return monaco.languages.CompletionItemKind.Function;
        case "constructor":
            return monaco.languages.CompletionItemKind.Constructor;
        case "field":
            return monaco.languages.CompletionItemKind.Field;
        case "variable":
            return monaco.languages.CompletionItemKind.Variable;
        case "class":
            return monaco.languages.CompletionItemKind.Class;
        case "interface":
            return monaco.languages.CompletionItemKind.Interface;
        case "module":
            return monaco.languages.CompletionItemKind.Module;
        case "property":
            return monaco.languages.CompletionItemKind.Property;
        case "unit":
            return monaco.languages.CompletionItemKind.Unit;
        case "value":
            return monaco.languages.CompletionItemKind.Value;
        case "enum":
            return monaco.languages.CompletionItemKind.Enum;
        case "keyword":
            return monaco.languages.CompletionItemKind.Keyword;
        case "snippet":
            return monaco.languages.CompletionItemKind.Snippet;
        case "color":
            return monaco.languages.CompletionItemKind.Color;
        case "file":
            return monaco.languages.CompletionItemKind.File;
        case "reference":
            return monaco.languages.CompletionItemKind.Reference;
        case "folder":
            return monaco.languages.CompletionItemKind.Folder;
        case "enummember":
            return monaco.languages.CompletionItemKind.EnumMember;
        case "constant":
            return monaco.languages.CompletionItemKind.Constant;
        case "struct":
            return monaco.languages.CompletionItemKind.Struct;
        case "event":
            return monaco.languages.CompletionItemKind.Event;
        case "operator":
            return monaco.languages.CompletionItemKind.Operator;
        case "typeparam":
            return monaco.languages.CompletionItemKind.TypeParameter;
        default:
            return monaco.languages.CompletionItemKind.Text;
    }
}

function mapLspCompletionItems(payload, range) {
    return normalizeArray(payload)
        .filter((item) => item && typeof item.label === "string")
        .map((item) => {
            const completionItem = {
                label: item.label,
                kind: mapPythonCompletionKind(item.kind),
                detail: normalizeText(item.detail),
                documentation: normalizeText(item.documentation),
                insertText: normalizeText(item.insertText) || item.label,
                filterText: normalizeText(item.filterText) || item.label,
                sortText: normalizeText(item.sortText) || item.label,
                range
            };

            if (item.isSnippet === true) {
                completionItem.insertTextRules = monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet;
            }

            return completionItem;
        });
}

function buildCompletionKey(item) {
    return [
        normalizeText(item.label),
        String(item.kind ?? ""),
        normalizeText(item.insertText),
        normalizeText(item.detail)
    ].join("|");
}

function mergeCompletionSuggestions(...groups) {
    const merged = [];
    const seen = new Set();

    for (const group of groups) {
        for (const item of normalizeArray(group)) {
            const key = buildCompletionKey(item);
            if (seen.has(key)) {
                continue;
            }

            seen.add(key);
            merged.push(item);
        }
    }

    return merged;
}

function normalizeLanguageFeatures(payload) {
    const coreMembers = normalizeArray(payload?.coreMembers)
        .filter((item) => item && typeof item.name === "string")
        .map((item) => ({
            name: item.name,
            kind: item.kind ?? "property",
            detail: item.detail ?? "",
            documentation: item.documentation ?? ""
        }));

    const namespaces = normalizeArray(payload?.namespaces)
        .filter((item) => item && typeof item.name === "string")
        .map((item) => ({
            name: item.name,
            identifier: item.identifier ?? "",
            displayName: item.displayName ?? item.name,
            functions: normalizeArray(item.functions)
                .filter((functionItem) => functionItem && typeof functionItem.name === "string")
                .map((functionItem) => ({
                    name: functionItem.name,
                    qualifiedName: functionItem.qualifiedName ?? `core.${item.name}.${functionItem.name}`,
                    signatureLabel: functionItem.signatureLabel ?? functionItem.name,
                    returnType: functionItem.returnType ?? "",
                    parameters: normalizeArray(functionItem.parameters)
                        .filter((parameter) => parameter && typeof parameter.name === "string")
                        .map((parameter) => ({
                            name: parameter.name,
                            label: parameter.label ?? parameter.name,
                            documentation: parameter.documentation ?? ""
                        })),
                    documentation: functionItem.documentation ?? item.displayName ?? ""
                }))
        }));

    const vsConstants = normalizeArray(payload?.vsConstants)
        .filter((item) => item && typeof item.name === "string")
        .map((item) => ({
            name: item.name,
            kind: item.kind ?? "constant",
            detail: item.detail ?? "",
            documentation: item.documentation ?? ""
        }));

    const videoNodeMembers = normalizeArray(payload?.videoNodeMembers)
        .filter((item) => item && typeof item.name === "string")
        .map((item) => ({
            name: item.name,
            kind: item.kind ?? "property",
            detail: item.detail ?? "",
            documentation: item.documentation ?? ""
        }));

    const installedPackages = normalizeArray(payload?.installedPackages)
        .filter((item) => typeof item === "string" && item.length > 0);

    return {
        isRuntimeReady: payload?.isRuntimeReady === true,
        runtimeSummary: payload?.runtimeSummary ?? "",
        coreMembers,
        namespaces,
        vsConstants,
        videoNodeMembers,
        installedPackages,
        templateSymbols: normalizeArray(payload?.templateSymbols)
    };
}

function normalizeQualifiedName(value) {
    return typeof value === "string"
        ? value.replace(/^vs\./, "")
        : "";
}

function buildLanguageFeatureIndex(features) {
    const namespaceMap = new Map();
    const functionMap = new Map();
    const vsConstantMap = new Map();
    const videoNodeMemberMap = new Map();
    const installedPackages = new Set(normalizeArray(features.installedPackages));

    for (const namespaceItem of features.namespaces) {
        namespaceMap.set(namespaceItem.name, namespaceItem);

        for (const functionItem of namespaceItem.functions) {
            functionMap.set(
                normalizeQualifiedName(functionItem.qualifiedName),
                {
                    ...functionItem,
                    namespaceName: namespaceItem.name,
                    namespaceDisplayName: namespaceItem.displayName
                });
        }
    }

    for (const constantItem of normalizeArray(features.vsConstants)) {
        vsConstantMap.set(constantItem.name, constantItem);
    }

    for (const memberItem of normalizeArray(features.videoNodeMembers)) {
        videoNodeMemberMap.set(memberItem.name, memberItem);
    }

    return {
        rootMembers: features.coreMembers,
        namespaceMap,
        functionMap,
        vsConstants: normalizeArray(features.vsConstants),
        vsConstantMap,
        videoNodeMembers: normalizeArray(features.videoNodeMembers),
        videoNodeMemberMap,
        installedPackages,
        templateSymbols: new Set(features.templateSymbols)
    };
}

function loadLanguageFeatures(payload, locale) {
    editorLanguage = locale === "en" ? "en" : "zh";
    languageFeatures = normalizeLanguageFeatures(payload);
    languageFeatureIndex = buildLanguageFeatureIndex(languageFeatures);
}

function mapMarkerSeverity(severity) {
    switch ((severity ?? "").toLowerCase()) {
        case "warning":
            return monaco.MarkerSeverity.Warning;
        case "info":
            return monaco.MarkerSeverity.Info;
        case "hint":
            return monaco.MarkerSeverity.Hint;
        default:
            return monaco.MarkerSeverity.Error;
    }
}

let latestDiagnostics = [];

function applyDiagnostics(payload) {
    if (!editorModel || typeof monaco === "undefined") {
        return;
    }

    const diagnostics = normalizeArray(payload?.diagnostics);
    latestDiagnostics = diagnostics;
    const markers = diagnostics.map((diagnostic) => ({
        severity: mapMarkerSeverity(diagnostic.severity),
        code: diagnostic.code ?? "",
        source: diagnostic.source ?? "vapoursynth",
        message: diagnostic.message ?? "Unknown diagnostic.",
        startLineNumber: Math.max(1, diagnostic.startLine ?? 1),
        startColumn: Math.max(1, diagnostic.startColumn ?? 1),
        endLineNumber: Math.max(1, diagnostic.endLine ?? diagnostic.startLine ?? 1),
        endColumn: Math.max(1, diagnostic.endColumn ?? diagnostic.startColumn ?? 1),
        relatedInformation: diagnostic.relatedText
            ? [{
                resource: editorModel.uri,
                startLineNumber: Math.max(1, diagnostic.startLine ?? 1),
                startColumn: Math.max(1, diagnostic.startColumn ?? 1),
                endLineNumber: Math.max(1, diagnostic.endLine ?? diagnostic.startLine ?? 1),
                endColumn: Math.max(1, diagnostic.endColumn ?? diagnostic.startColumn ?? 1),
                message: diagnostic.relatedText
            }]
            : []
    }));

    monaco.editor.setModelMarkers(editorModel, diagnosticsOwner, markers);
}

function buildState() {
    if (!editorInstance || !editorModel || typeof monaco === "undefined") {
        return {
            text: "",
            line: 1,
            column: 1,
            lineCount: 1,
            charCount: 0,
            binding: currentDocumentBinding
        };
    }

    const position = editorInstance.getPosition() ?? { lineNumber: 1, column: 1 };
    const text = editorModel.getValue(monaco.editor.EndOfLinePreference.LF);

    return {
        text,
        line: position.lineNumber,
        column: position.column,
        lineCount: editorModel.getLineCount(),
        charCount: text.length,
        binding: currentDocumentBinding
    };
}

function queueBufferBroadcast() {
    window.clearTimeout(bufferTimer);
    bufferTimer = window.setTimeout(() => {
        postMessage({
            type: "bufferChanged",
            ...buildState()
        });
    }, 130);
}

function queueCursorBroadcast() {
    window.clearTimeout(cursorTimer);
    cursorTimer = window.setTimeout(() => {
        if (!editorInstance || !editorModel || typeof monaco === "undefined") {
            return;
        }

        const position = editorInstance.getPosition() ?? { lineNumber: 1, column: 1 };
        postMessage({
            type: "cursorChanged",
            line: position.lineNumber,
            column: position.column,
            lineCount: editorModel.getLineCount(),
            charCount: editorModel.getValueLength(monaco.editor.EndOfLinePreference.LF)
        });
    }, 20);
}

function focusEditor() {
    editorInstance?.focus();
}

function captureStateJson() {
    return JSON.stringify(buildState());
}

function clearDiagnostics() {
    latestDiagnostics = [];
    if (!editorModel || typeof monaco === "undefined") {
        return;
    }

    monaco.editor.setModelMarkers(editorModel, diagnosticsOwner, []);
}

function loadDocument(payload, options) {
    const shouldBroadcastState = options?.broadcastState !== false;
    const nextBinding = normalizeDocumentBinding(payload?.binding);
    if (payload?.binding != null && !nextBinding) {
        return { loaded: false, binding: null };
    }

    if (!editorModel || !editorInstance || typeof monaco === "undefined") {
        return { loaded: false, binding: null };
    }

    window.clearTimeout(bufferTimer);
    window.clearTimeout(cursorTimer);
    pendingDocumentText = normalizeText(payload?.text);
    pendingDocumentFilePath = normalizeText(payload?.filePath);
    cancelPendingLanguageRequests("Document changed.");

    suppressModelEvents = true;
    try {
        editorModel.setValue(pendingDocumentText);
        editorModel.setEOL(monaco.editor.EndOfLineSequence.LF);
        editorInstance.setScrollPosition({ scrollTop: 0, scrollLeft: 0 });
        editorInstance.setPosition({ lineNumber: 1, column: 1 });
        editorInstance.revealPositionInCenter({ lineNumber: 1, column: 1 });
    } finally {
        suppressModelEvents = false;
    }

    currentDocumentPath = pendingDocumentFilePath;
    currentDocumentBinding = nextBinding;

    clearDiagnostics();
    if (shouldBroadcastState) {
        queueBufferBroadcast();
        queueCursorBroadcast();
    }
    focusEditor();
    return { loaded: true, binding: currentDocumentBinding };
}

function buildInsertionRange(target) {
    if (!editorInstance || !editorModel || typeof monaco === "undefined") {
        return null;
    }

    if (target === "newLine") {
        const position = editorInstance.getPosition() ?? { lineNumber: 1, column: 1 };
        const lineNumber = Math.max(1, position.lineNumber);
        const lineMaxColumn = editorModel.getLineMaxColumn(lineNumber);
        return new monaco.Range(lineNumber, lineMaxColumn, lineNumber, lineMaxColumn);
    }

    return editorInstance.getSelection()
        ?? (() => {
            const position = editorInstance.getPosition() ?? { lineNumber: 1, column: 1 };
            return new monaco.Range(
                position.lineNumber,
                position.column,
                position.lineNumber,
                position.column);
        })();
}

function insertText(payload) {
    if (!editorInstance || !editorModel || typeof monaco === "undefined") {
        return false;
    }

    const text = normalizeText(payload?.text);
    if (!text) {
        return false;
    }

    const target = normalizeText(payload?.target);
    const range = buildInsertionRange(target);
    if (!range) {
        return false;
    }

    let insertValue = text;
    if (target === "newLine" && editorModel.getValueLength() > 0) {
        insertValue = "\n" + insertValue;
    }

    const beforeValue = editorModel.getValue();
    const applied = editorInstance.executeEdits("vsWorkspaceHost", [{
        range,
        text: insertValue,
        forceMoveMarkers: true
    }]);

    if (!applied || editorModel.getValue() === beforeValue) {
        return false;
    }

    queueBufferBroadcast();
    queueCursorBroadcast();
    focusEditor();
    return true;
}

function stripSnippetPlaceholders(snippet) {
    return snippet
        .replace(/\$\{[0-9]+:([^}]*)\}/g, "$1")
        .replace(/\$\{[0-9]+\}/g, "")
        .replace(/\$[0-9]+/g, "");
}

function insertSnippet(payload) {
    if (!editorInstance || !editorModel || typeof monaco === "undefined") {
        return false;
    }

    const snippet = normalizeText(payload?.snippet);
    if (!snippet) {
        return false;
    }

    const target = normalizeText(payload?.target);
    const range = buildInsertionRange(target);
    if (!range) {
        return false;
    }

    const snippetText = target === "newLine" && editorModel.getValueLength() > 0
        ? "\n" + snippet
        : snippet;

    editorInstance.setSelection(range);
    editorInstance.focus();

    const snippetController = editorInstance.getContribution?.("snippetController2");
    if (snippetController && typeof snippetController.insert === "function") {
        const beforeValue = editorModel.getValue();
        snippetController.insert(snippetText);
        if (editorModel.getValue() !== beforeValue) {
            queueBufferBroadcast();
            queueCursorBroadcast();
            focusEditor();
            return true;
        }
    }

    return insertText({
        text: stripSnippetPlaceholders(snippetText),
        target: "cursor"
    });
}

async function runAction(actionId) {
    if (!editorInstance) {
        return;
    }

    const action = editorInstance.getAction(actionId);
    if (action) {
        await action.run();
    }
}

async function executeCommand(command) {
    if (!editorInstance) {
        return;
    }

    switch (command) {
        case "undo":
            editorInstance.trigger("vsWorkspaceHost", "undo", null);
            break;
        case "redo":
            editorInstance.trigger("vsWorkspaceHost", "redo", null);
            break;
        case "find":
            await runAction("actions.find");
            break;
        case "replace":
            await runAction("editor.action.startFindReplaceAction");
            break;
        case "goto":
            await runAction("editor.action.gotoLine");
            break;
        case "suggest":
            editorInstance.focus();
            await runAction("editor.action.triggerSuggest");
            break;
        case "rename":
            editorInstance.focus();
            await runAction("editor.action.rename");
            break;
        case "quickFix":
            editorInstance.focus();
            await runAction("editor.action.quickFix");
            break;
        case "toggleWordWrap": {
            const currentWrap = editorInstance.getOption(monaco.editor.EditorOption.wordWrap);
            editorInstance.updateOptions({ wordWrap: currentWrap === "on" ? "off" : "on" });
            break;
        }
        case "zoomIn":
            adjustEditorFontSize(1);
            break;
        case "zoomOut":
            adjustEditorFontSize(-1);
            break;
        case "zoomReset":
            setEditorFontSize(14);
            break;
        case "focus":
            focusEditor();
            break;
    }

    queueCursorBroadcast();
}

function setEditorFontSize(nextSize) {
    if (!editorInstance) {
        return;
    }
    const clamped = Math.max(10, Math.min(28, Math.round(nextSize)));
    const nextLineHeight = Math.round(clamped * 22 / 14);
    editorInstance.updateOptions({ fontSize: clamped, lineHeight: nextLineHeight });
}

function adjustEditorFontSize(delta) {
    if (!editorInstance || typeof monaco === "undefined") {
        return;
    }
    const current = editorInstance.getOption(monaco.editor.EditorOption.fontSize) || 14;
    setEditorFontSize(current + delta);
}

function revealLine(lineNumber) {
    if (!editorInstance || !editorModel) {
        return false;
    }
    const target = Math.max(1, Math.min(Number(lineNumber) || 1, editorModel.getLineCount()));
    editorInstance.setPosition({ lineNumber: target, column: 1 });
    editorInstance.revealLineInCenter(target);
    editorInstance.focus();
    queueCursorBroadcast();
    return true;
}

function dispatchHostCommand(command) {
    postMessage({
        type: "hostCommand",
        command
    });
}

function resolveEditorThemeName() {
    if (hostTheme === "dark") {
        return "dark";
    }

    if (hostTheme === "light") {
        return "light";
    }

    return colorScheme.matches ? "dark" : "light";
}

function updateDocumentTheme() {
    const themeName = resolveEditorThemeName();
    document.documentElement.dataset.theme = themeName;
    return themeName;
}

function defineThemes() {
    monaco.editor.defineTheme("vapoursynth-workspace-light", {
        base: "vs",
        inherit: true,
        rules: [
            { token: "keyword", foreground: "8f3a07", fontStyle: "bold" },
            { token: "string", foreground: "1b6a3a" },
            { token: "comment", foreground: "897565", fontStyle: "italic" },
            { token: "number", foreground: "8c5a18" }
        ],
        colors: {
            "editor.background": "#00000000",
            "editor.foreground": "#221912",
            "editorLineNumber.foreground": "#8e7768",
            "editorLineNumber.activeForeground": "#3d2f23",
            "editorCursor.foreground": "#b76124",
            "editor.selectionBackground": "#d98c593a",
            "editor.inactiveSelectionBackground": "#d98c5922",
            "editor.lineHighlightBackground": "#b7612416",
            "editor.lineHighlightBorder": "#00000000",
            "editorIndentGuide.background1": "#d8c9ba",
            "editorIndentGuide.activeBackground1": "#b08e73",
            "editorBracketMatch.background": "#b7612418",
            "editorBracketMatch.border": "#d07c42",
            "editorWidget.background": "#f6efe7",
            "editorWidget.border": "#d7c5b2",
            "editorSuggestWidget.background": "#f6efe7",
            "editorSuggestWidget.border": "#d7c5b2",
            "editorSuggestWidget.selectedBackground": "#e8d5c4",
            "editor.findMatchBackground": "#efb77a70",
            "editor.findMatchHighlightBackground": "#efb77a33",
            "editor.foldBackground": "#b7612410",
            "scrollbarSlider.background": "#9c7b5b55",
            "scrollbarSlider.hoverBackground": "#9c7b5b77",
            "scrollbarSlider.activeBackground": "#9c7b5b99"
        }
    });

    monaco.editor.defineTheme("vapoursynth-workspace-dark", {
        base: "vs-dark",
        inherit: true,
        rules: [
            { token: "keyword", foreground: "f2925f", fontStyle: "bold" },
            { token: "string", foreground: "8ed08a" },
            { token: "comment", foreground: "7d919f", fontStyle: "italic" },
            { token: "number", foreground: "e1b96f" }
        ],
        colors: {
            "editor.background": "#00000000",
            "editor.foreground": "#e6e8ea",
            "editorLineNumber.foreground": "#6e818d",
            "editorLineNumber.activeForeground": "#dde4e8",
            "editorCursor.foreground": "#ef8451",
            "editor.selectionBackground": "#ef845140",
            "editor.inactiveSelectionBackground": "#ef845126",
            "editor.lineHighlightBackground": "#ef845116",
            "editor.lineHighlightBorder": "#00000000",
            "editorIndentGuide.background1": "#30414d",
            "editorIndentGuide.activeBackground1": "#5c7381",
            "editorBracketMatch.background": "#ef845118",
            "editorBracketMatch.border": "#ef8451",
            "editorWidget.background": "#202a31",
            "editorWidget.border": "#30414d",
            "editorSuggestWidget.background": "#202a31",
            "editorSuggestWidget.border": "#30414d",
            "editorSuggestWidget.selectedBackground": "#2b3942",
            "editor.findMatchBackground": "#f3b17255",
            "editor.findMatchHighlightBackground": "#f3b1722d",
            "editor.foldBackground": "#ef845110",
            "scrollbarSlider.background": "#6d879655",
            "scrollbarSlider.hoverBackground": "#6d879677",
            "scrollbarSlider.activeBackground": "#6d879699"
        }
    });
}

function applyTheme() {
    const themeName = updateDocumentTheme();

    if (typeof monaco === "undefined") {
        return;
    }

    monaco.editor.setTheme(
        themeName === "dark"
            ? "vapoursynth-workspace-dark"
            : "vapoursynth-workspace-light");
}

function applyHostTheme(payload) {
    const requestedTheme = normalizeText(payload?.theme).toLowerCase();
    hostTheme = requestedTheme === "dark" || requestedTheme === "light"
        ? requestedTheme
        : "";

    applyTheme();
}

function registerHostCommands() {
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyN, () => {
        dispatchHostCommand("new");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyO, () => {
        dispatchHostCommand("open");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => {
        dispatchHostCommand("save");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyMod.Shift | monaco.KeyCode.KeyS, () => {
        dispatchHostCommand("saveAs");
    });
    editorInstance.addCommand(monaco.KeyCode.F5, () => {
        dispatchHostCommand("preview");
    });
    editorInstance.addCommand(monaco.KeyMod.Shift | monaco.KeyCode.F5, () => {
        dispatchHostCommand("previewNode");
    });
    editorInstance.addCommand(monaco.KeyCode.F9, () => {
        dispatchHostCommand("encode");
    });

    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyF, () => {
        void executeCommand("find");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyH, () => {
        void executeCommand("replace");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyG, () => {
        void executeCommand("goto");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Space, () => {
        void executeCommand("suggest");
    });
    editorInstance.addCommand(monaco.KeyMod.Alt | monaco.KeyCode.KeyZ, () => {
        void executeCommand("toggleWordWrap");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Equal, () => {
        void executeCommand("zoomIn");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.NumpadAdd, () => {
        void executeCommand("zoomIn");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Minus, () => {
        void executeCommand("zoomOut");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.NumpadSubtract, () => {
        void executeCommand("zoomOut");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Digit0, () => {
        void executeCommand("zoomReset");
    });
    editorInstance.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Numpad0, () => {
        void executeCommand("zoomReset");
    });
}

function matchesPrefix(value, prefix) {
    return prefix.length === 0
        || value.toLowerCase().startsWith(prefix.toLowerCase());
}

function getWordRange(position) {
    const word = editorModel?.getWordUntilPosition(position);
    if (!word) {
        return {
            startLineNumber: position.lineNumber,
            endLineNumber: position.lineNumber,
            startColumn: position.column,
            endColumn: position.column
        };
    }

    return {
        startLineNumber: position.lineNumber,
        endLineNumber: position.lineNumber,
        startColumn: word.startColumn,
        endColumn: word.endColumn
    };
}

const NON_CLIP_VARIABLES = new Set(["core", "vs", "os", "sys", "math", "Path", "path"]);
const PYTHON_KEYWORDS = new Set([
    "False", "None", "True", "and", "as", "assert", "async", "await",
    "break", "class", "continue", "def", "del", "elif", "else", "except",
    "finally", "for", "from", "global", "if", "import", "in", "is",
    "lambda", "nonlocal", "not", "or", "pass", "raise", "return", "try",
    "while", "with", "yield"
]);

function resolveUniqueVariableName(baseName, boundNames) {
    const candidate = (baseName || "").trim();
    if (!candidate || !boundNames.has(candidate)) {
        return candidate;
    }
    const separator = /\d$/.test(candidate) ? "_" : "";
    for (let suffix = 2; ; suffix++) {
        const next = `${candidate}${separator}${suffix}`;
        if (!boundNames.has(next)) {
            return next;
        }
    }
}

const PURE_LITERAL_RHS_REGEX = /^(?:[rRbBuUfF]{0,2}(?:"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*')|-?\d+(?:\.\d+)?|True|False|None|\[.*\]|\{.*\})$/;

function isLikelyPipelineVarAssignment(varName, rhs) {
    if (!varName
        || NON_CLIP_VARIABLES.has(varName)
        || varName.startsWith("_")
        || varName.endsWith("_enabled")) {
        return false;
    }
    const trimmedRhs = (rhs || "").replace(/#.*$/, "").trim();
    if (!trimmedRhs || PURE_LITERAL_RHS_REGEX.test(trimmedRhs)) {
        return false;
    }
    return true;
}

function findTopLevelAssignmentInLine(line) {
    let depth = 0;
    let quote = null;
    let tripleQuote = null;
    for (let i = 0; i < line.length; i++) {
        const ch = line[i];
        if (tripleQuote) {
            if (ch === "\\") { i++; continue; }
            if (line.slice(i, i + 3) === tripleQuote) {
                tripleQuote = null;
                i += 2;
            }
            continue;
        }
        if (quote) {
            if (ch === "\\") { i++; continue; }
            if (ch === quote) quote = null;
            continue;
        }
        if (ch === "#") break;
        if (ch === "\"" || ch === "'") {
            if (line.slice(i, i + 3) === ch.repeat(3)) {
                tripleQuote = ch.repeat(3);
                i += 2;
            } else {
                quote = ch;
            }
        } else if (ch === "(" || ch === "[" || ch === "{") {
            depth++;
        } else if (ch === ")" || ch === "]" || ch === "}") {
            depth = Math.max(0, depth - 1);
        } else if (ch === "=" && depth === 0) {
            const nextIsEq = i + 1 < line.length && line[i + 1] === "=";
            const prevChar = i > 0 ? line[i - 1] : "";
            if (nextIsEq || prevChar === "!" || prevChar === "<" || prevChar === ">" || prevChar === "=" || prevChar === ":") {
                continue;
            }
            const isAugmented = "+-*/%&|^@".includes(prevChar);
            let lhsEnd = isAugmented ? i - 1 : i;
            if (isAugmented && lhsEnd > 0 && line[lhsEnd - 1] === prevChar && (prevChar === "*" || prevChar === "/")) {
                lhsEnd--;
            }
            const lhsText = line.slice(0, lhsEnd);
            if (!lhsText.trim()) return null;
            return { lhsText, rhsStartIndex: i + 1, isAugmented };
        }
    }
    return null;
}

function assignmentLhsContainsIdentifier(lhsText, identifier) {
    let bracketDepth = 0;
    for (let i = 0; i < lhsText.length; i++) {
        const ch = lhsText[i];
        if (ch === ":" && bracketDepth === 0) break;
        if (ch === "[") { bracketDepth++; continue; }
        if (ch === "]") { bracketDepth = Math.max(0, bracketDepth - 1); continue; }
        if (bracketDepth > 0) continue;
        if (/[A-Za-z_]/.test(ch)) {
            const start = i;
            i++;
            while (i < lhsText.length && /[A-Za-z0-9_]/.test(lhsText[i])) i++;
            let prev = start - 1;
            while (prev >= 0 && (lhsText[prev] === " " || lhsText[prev] === "\t")) prev--;
            if ((prev < 0 || lhsText[prev] !== ".") && lhsText.slice(start, i) === identifier) {
                return true;
            }
            i--;
        }
    }
    return false;
}

function advanceBracketDepthForSkippedLine(line, currentDepth) {
    let depth = currentDepth;
    let quote = null;
    for (let i = 0; i < line.length; i++) {
        const ch = line[i];
        if (quote) {
            if (ch === "\\") { i++; continue; }
            if (ch === quote) quote = null;
            continue;
        }
        if (ch === "#") break;
        if (ch === "\"" || ch === "'") quote = ch;
        else if (ch === "(" || ch === "[" || ch === "{") depth++;
        else if (ch === ")" || ch === "]" || ch === "}") depth = Math.max(0, depth - 1);
    }
    return depth;
}

function parseSetOutputIndexJs(rawArgs) {
    const trimmedArgs = (rawArgs || "").trim();
    if (!trimmedArgs) return 0;
    let firstArg = trimmedArgs.split(",")[0].trim();
    if (firstArg.startsWith("index=")) firstArg = firstArg.slice("index=".length).trim();
    const parsed = Number.parseInt(firstArg, 10);
    return Number.isNaN(parsed) ? 0 : parsed;
}

function isSiblingCompoundClauseJs(trimmedStart) {
    return /^(?:elif(?:\s|\()|else[ \t]*:|except(?:[ \t]|$|:)|finally[ \t]*:)/.test(trimmedStart);
}

function buildDownstreamRewriteEdits(model, startLineNumber, oldVar, newVar, targetOutputIndex = 0) {
    if (!oldVar || !newVar || oldVar === newVar) {
        return [];
    }

    const edits = [];
    const lineCount = model.getLineCount();
    let openTripleQuote = null;
    let skipDefOrClassIndent = null;
    let skipBranchIndent = null;
    let pendingRebindIndent = null;
    let skipBranchAfterCurrentStatement = null;
    let skippingImportDepth = 0;
    let skippingImportLineContinuation = false;
    let parenDepth = 0;
    let stopAfterCurrentStatement = false;

    for (let lineNum = startLineNumber; lineNum <= lineCount; lineNum++) {
        const line = model.getLineContent(lineNum);

        if (skippingImportDepth > 0 || skippingImportLineContinuation) {
            skippingImportDepth = advanceBracketDepthForSkippedLine(line, skippingImportDepth);
            skippingImportLineContinuation = line.trimEnd().endsWith("\\");
            continue;
        }

        if (!openTripleQuote && skipDefOrClassIndent !== null) {
            if (!line.trim()) continue;
            const indent = line.length - line.trimStart().length;
            if (indent > skipDefOrClassIndent) continue;
            skipDefOrClassIndent = null;
        }

        if (!openTripleQuote && parenDepth === 0) {
            const trimmedStart = line.trimStart();
            if (!trimmedStart || trimmedStart.startsWith("#")) continue;

            const currentIndent = line.length - trimmedStart.length;
            const isSiblingClause = isSiblingCompoundClauseJs(trimmedStart);

            if (skipBranchIndent !== null) {
                if (currentIndent >= skipBranchIndent) continue;
                if (isSiblingClause) {
                    skipBranchIndent = null;
                } else if (currentIndent === 0) {
                    break;
                } else {
                    skipBranchIndent = currentIndent;
                    pendingRebindIndent = pendingRebindIndent === null
                        ? currentIndent
                        : Math.min(pendingRebindIndent, currentIndent);
                    continue;
                }
            } else if (pendingRebindIndent !== null
                && currentIndent < pendingRebindIndent
                && !isSiblingClause) {
                if (currentIndent === 0) {
                    break;
                }
                skipBranchIndent = currentIndent;
                pendingRebindIndent = currentIndent;
                continue;
            }

            if (currentIndent === 0
                && (line.startsWith("import ") || line.startsWith("from "))) {
                skippingImportDepth = advanceBracketDepthForSkippedLine(line, 0);
                skippingImportLineContinuation = line.trimEnd().endsWith("\\");
                continue;
            }
            if (/^[ \t]*(?:async[ \t]+)?(?:def|class)[ \t]+[A-Za-z_][A-Za-z0-9_]*\b/.test(line)) {
                skipDefOrClassIndent = currentIndent;
                continue;
            }

            const setOutMatch = /^[ \t]*[A-Za-z_][A-Za-z0-9_]*\.set_output\s*\(([^)]*)\)/.exec(line);
            if (setOutMatch && parseSetOutputIndexJs(setOutMatch[1]) !== targetOutputIndex) {
                continue;
            }
        }

        const lineIndent = line.length - line.trimStart().length;
        let startOffset = 0;
        if (!openTripleQuote && parenDepth === 0) {
            const assign = findTopLevelAssignmentInLine(line);
            if (assign) {
                const rebindsOldVar = assignmentLhsContainsIdentifier(assign.lhsText, oldVar);
                if (rebindsOldVar) {
                    if (lineIndent === 0) {
                        stopAfterCurrentStatement = true;
                    } else {
                        skipBranchAfterCurrentStatement = lineIndent;
                    }
                }
                startOffset = assign.rhsStartIndex;
            }
        }

        let i = startOffset;
        while (i < line.length) {
            if (openTripleQuote) {
                if (line[i] === "\\" && i + 1 < line.length) { i += 2; continue; }
                if (line.slice(i, i + 3) === openTripleQuote) {
                    openTripleQuote = null;
                    i += 3;
                    continue;
                }
                i++;
                continue;
            }

            const ch = line[i];
            if (ch === "#") break;
            if (ch === "\"" || ch === "'") {
                if (line.slice(i, i + 3) === ch.repeat(3)) {
                    openTripleQuote = ch.repeat(3);
                    i += 3;
                    continue;
                }
                i++;
                while (i < line.length) {
                    if (line[i] === "\\" && i + 1 < line.length) { i += 2; continue; }
                    if (line[i] === ch) { i++; break; }
                    i++;
                }
                continue;
            }

            if (ch === "(" || ch === "[" || ch === "{") {
                parenDepth++;
                i++;
                continue;
            }
            if (ch === ")" || ch === "]" || ch === "}") {
                parenDepth = Math.max(0, parenDepth - 1);
                i++;
                continue;
            }

            if (/[A-Za-z_]/.test(ch)) {
                const tokStart = i;
                i++;
                while (i < line.length && /[A-Za-z0-9_]/.test(line[i])) i++;
                const tok = line.slice(tokStart, i);
                if (tok === oldVar) {
                    let isMatch = !(i < line.length && (line[i] === "\"" || line[i] === "'"));
                    if (isMatch) {
                        let prev = tokStart - 1;
                        while (prev >= 0 && (line[prev] === " " || line[prev] === "\t")) prev--;
                        if (prev >= 0 && line[prev] === ".") isMatch = false;
                    }
                    if (isMatch) {
                        let next = i;
                        while (next < line.length && (line[next] === " " || line[next] === "\t")) next++;
                        if (next < line.length) {
                            const nextIsSingleEq = line[next] === "=" && line[next + 1] !== "=";
                            const nextIsWalrus = line[next] === ":" && line[next + 1] === "=";
                            if (nextIsSingleEq || nextIsWalrus) isMatch = false;
                        }
                    }
                    if (isMatch) {
                        edits.push({
                            range: new monaco.Range(lineNum, tokStart + 1, lineNum, i + 1),
                            text: newVar
                        });
                    }
                }
                continue;
            }
            i++;
        }

        if (!openTripleQuote && parenDepth === 0 && !line.trimEnd().endsWith("\\")) {
            if (stopAfterCurrentStatement) {
                break;
            }
            if (skipBranchAfterCurrentStatement !== null) {
                skipBranchIndent = skipBranchAfterCurrentStatement;
                pendingRebindIndent = pendingRebindIndent === null
                    ? skipBranchAfterCurrentStatement
                    : Math.min(pendingRebindIndent, skipBranchAfterCurrentStatement);
                skipBranchAfterCurrentStatement = null;
            }
        }
    }

    return edits;
}

function collectModelClipVariables(model, cursorLine = 0) {
    const vars = new Set();
    const boundNames = new Set([...NON_CLIP_VARIABLES, ...PYTHON_KEYWORDS]);
    const importedNames = new Set();
    const importedModules = new Map(); // moduleName -> alias
    const importedSymbols = new Map(); // module.symbol -> alias
    let hasCore = false;
    let shadowsVs = false;
    let shadowsCore = false;
    let pendingHeaderKind = null; // "def" | "from"
    let pendingHeaderDepth = 0;
    let pendingFromCanonical = false;
    let lastImportLine = 0;
    let outputVar = "";
    let outputLine = 0;
    let firstOutputVar = "";
    let firstOutputLine = 0;
    let lastAssignedVar = "";
    let lastPipelineVarBeforeCursor = "";
    let firstDownstreamPipelineLine = 0;
    const lineCount = model.getLineCount();

    const stripStringsAndComment = (text) => {
        let out = "";
        let quote = null;
        for (let i = 0; i < text.length; i++) {
            const ch = text[i];
            if (quote) {
                if (ch === "\\" && i + 1 < text.length) {
                    i++;
                } else if (ch === quote) {
                    quote = null;
                }
            } else if (ch === "#" ) {
                break;
            } else if (ch === "'" || ch === "\"") {
                quote = ch;
                out += " ";
            } else {
                out += ch;
            }
        }
        return out;
    };

    const markShadowId = (name) => {
        if (name === "vs") shadowsVs = true;
        else if (name === "core") shadowsCore = true;
    };

    const markShadowFromTargetList = (targetExpr) => {
        const cleaned = targetExpr.replace(/\.[A-Za-z_][A-Za-z0-9_]*/g, "");
        for (const match of cleaned.matchAll(/\b(vs|core)\b/g)) {
            markShadowId(match[1]);
        }
    };

    const markShadowFromParamSegment = (segment) => {
        for (const rawParam of segment.split(",")) {
            const param = rawParam.trim().replace(/^\*{1,2}/, "").trim();
            const match = /^([A-Za-z_][A-Za-z0-9_]*)\b/.exec(param);
            if (match) markShadowId(match[1]);
        }
    };

    const markShadowFromImportSegment = (segment, isCanonicalCoreSource) => {
        for (const rawItem of segment.replace(/[()]/g, "").split(",")) {
            const item = rawItem.trim();
            if (!item) continue;
            const aliasMatch = /^([A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+([A-Za-z_][A-Za-z0-9_]*))?/.exec(item);
            if (!aliasMatch) continue;
            const orig = aliasMatch[1];
            const bound = aliasMatch[2] || orig;
            if (bound === "vs") shadowsVs = true;
            if (bound === "core" && !(isCanonicalCoreSource && orig === "core")) shadowsCore = true;
        }
    };

    const countParens = (text) => {
        let delta = 0;
        for (const ch of text) {
            if (ch === "(") delta++;
            else if (ch === ")") delta--;
        }
        return delta;
    };

    const inspectCodeForShadowing = (code) => {
        if (!code) return;
        if (pendingHeaderKind) {
            if (pendingHeaderKind === "def") {
                const closeIdx = code.indexOf(")");
                markShadowFromParamSegment(closeIdx >= 0 ? code.slice(0, closeIdx) : code);
            } else if (pendingHeaderKind === "from") {
                markShadowFromImportSegment(code, pendingFromCanonical);
            }
            pendingHeaderDepth += countParens(code);
            if (pendingHeaderDepth <= 0) {
                pendingHeaderKind = null;
                pendingHeaderDepth = 0;
                pendingFromCanonical = false;
            }
            return;
        }

        for (const part of code.split(";")) {
            const stmt = part.trim();
            if (!stmt) continue;

            // import ...
            const impMatch = /^import\s+(.+)$/.exec(stmt);
            if (impMatch) {
                for (const rawItem of impMatch[1].split(",")) {
                    const item = rawItem.trim();
                    const m = /^([A-Za-z_][A-Za-z0-9_.]*)(?:\s+as\s+([A-Za-z_][A-Za-z0-9_]*))?$/.exec(item);
                    if (!m) continue;
                    const mod = m[1];
                    const bound = m[2] || mod.split(".")[0];
                    if (bound === "vs" && mod !== "vapoursynth") shadowsVs = true;
                    if (bound === "core") shadowsCore = true;
                }
                continue;
            }

            // from ... import ...
            const frmMatch = /^from\s+([A-Za-z_][A-Za-z0-9_.]*)\s+import\s+(.+)$/.exec(stmt);
            if (frmMatch) {
                const mod = frmMatch[1];
                const rhs = frmMatch[2];
                const isCanonical = mod === "vapoursynth" || mod === "vstools";
                markShadowFromImportSegment(rhs, isCanonical);
                const parenDelta = countParens(rhs);
                if (parenDelta > 0) {
                    pendingHeaderKind = "from";
                    pendingHeaderDepth = parenDelta;
                    pendingFromCanonical = isCanonical;
                }
                continue;
            }

            // def / async def
            const defHeader = /^(?:async\s+)?def\s+([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)$/.exec(stmt);
            if (defHeader) {
                markShadowId(defHeader[1]);
                const rest = defHeader[2];
                const parenDelta = 1 + countParens(rest);
                const closeIdx = rest.lastIndexOf(")");
                markShadowFromParamSegment(parenDelta <= 0 && closeIdx >= 0 ? rest.slice(0, closeIdx) : rest);
                if (parenDelta > 0) {
                    pendingHeaderKind = "def";
                    pendingHeaderDepth = parenDelta;
                }
                continue;
            }

            // class
            const clsHeader = /^class\s+([A-Za-z_][A-Za-z0-9_]*)\b/.exec(stmt);
            if (clsHeader) {
                markShadowId(clsHeader[1]);
                continue;
            }

            // for <targets> in <iter>:
            const forHeader = /^(?:async\s+)?for\s+(.+?)\s+in\b/.exec(stmt);
            if (forHeader) {
                markShadowFromTargetList(forHeader[1]);
                continue;
            }

            // with ... as <target> / except ... as <target>
            for (const asMatch of stmt.matchAll(/\bas\s+([^,:]+)/g)) {
                markShadowFromTargetList(asMatch[1]);
            }

            // lambda <params>:
            for (const lamMatch of stmt.matchAll(/\blambda\b([^:]*):/g)) {
                markShadowFromParamSegment(lamMatch[1]);
            }

            // walrus (core := ...) / (vs := ...)
            for (const walrusMatch of stmt.matchAll(/\b(vs|core)\s*:=/g)) {
                markShadowId(walrusMatch[1]);
            }

            // annotated variable without assignment: core: dict
            const annOnly = /^\s*(vs|core)\s*:[^=]/.exec(stmt);
            if (annOnly && !stmt.includes("=")) {
                markShadowId(annOnly[1]);
                continue;
            }

            // single or chained assignments: x = core = {}, (a, core) = ..., a, *core = ...
            if (!/^core\s*=\s*vs\.core\s*$/.test(stmt)) {
                const assignParts = stmt.split(/(?<![=!<>:+\-*/%&|^])=(?!=)/);
                if (assignParts.length > 1) {
                    for (let i = 0; i < assignParts.length - 1; i++) {
                        const lhs = assignParts[i].replace(/:[^=]*$/, "");
                        markShadowFromTargetList(lhs);
                    }
                }
            }
        }
    };

    const parseOutputIndex = (rawArgs) => {
        const trimmedArgs = (rawArgs || "").trim();
        if (!trimmedArgs) return 0;
        let firstArg = trimmedArgs.split(",")[0].trim();
        if (firstArg.startsWith("index=")) firstArg = firstArg.slice("index=".length).trim();
        const parsed = Number.parseInt(firstArg, 10);
        return Number.isNaN(parsed) ? 0 : parsed;
    };

    for (let lineNum = 1; lineNum <= lineCount; lineNum++) {
        const line = model.getLineContent(lineNum);
        const trimmed = line.trim();
        if (!trimmed || trimmed.startsWith("#")) {
            continue;
        }

        if (lineNum <= cursorLine) {
            inspectCodeForShadowing(stripStringsAndComment(trimmed));
        }

        const importMatch = /^import\s+([A-Za-z_][A-Za-z0-9_\.]*)(?:\s+as\s+([A-Za-z_][A-Za-z0-9_]*))?/.exec(trimmed);
        if (importMatch) {
            const mod = importMatch[1];
            const alias = importMatch[2] || mod.split(".")[0];
            importedNames.add(alias);
            boundNames.add(alias);
            importedModules.set(mod, alias);
            lastImportLine = lineNum;
            continue;
        }

        const fromMatch = /^from\s+([A-Za-z_][A-Za-z0-9_\.]*)\s+import\s+(.+)$/.exec(trimmed);
        if (fromMatch) {
            const mod = fromMatch[1];
            lastImportLine = lineNum;
            for (const part of fromMatch[2].split(",")) {
                const entry = part.trim();
                const aliasMatch = /^([A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+([A-Za-z_][A-Za-z0-9_]*))?/.exec(entry);
                if (aliasMatch) {
                    const orig = aliasMatch[1];
                    const alias = aliasMatch[2] || orig;
                    importedNames.add(alias);
                    boundNames.add(alias);
                    importedSymbols.set(`${mod}.${orig}`, alias);
                    if ((mod === "vapoursynth" || mod === "vstools") && alias === "core") {
                        hasCore = true;
                    }
                }
            }
            continue;
        }

        if (/^core\s*=/.test(trimmed)) {
            hasCore = true;
            continue;
        }

        const defMatch = /^(?:async\s+)?(?:def|class)\s+([A-Za-z_][A-Za-z0-9_]*)\b/.exec(trimmed);
        if (defMatch) {
            boundNames.add(defMatch[1]);
            continue;
        }

        const outMatch = /^([A-Za-z_][A-Za-z0-9_]*)\.set_output\s*\(([^)]*)\)/.exec(trimmed);
        if (outMatch) {
            const outIdx = parseOutputIndex(outMatch[2]);
            if (!firstOutputVar) {
                firstOutputVar = outMatch[1];
                firstOutputLine = lineNum;
            }
            if (outIdx === 0) {
                outputVar = outMatch[1];
                outputLine = lineNum;
            }
            vars.add(outMatch[1]);
            boundNames.add(outMatch[1]);
            continue;
        }

        const boundAssignMatch = /^\s*([A-Za-z_][A-Za-z0-9_]*(?:\s*,\s*[A-Za-z_][A-Za-z0-9_]*)*)\s*(?::[^=]+)?=(?!=)/.exec(line);
        if (boundAssignMatch) {
            for (const target of boundAssignMatch[1].split(",")) {
                const id = target.trim();
                if (id) boundNames.add(id);
                if (lineNum <= cursorLine && boundAssignMatch[1].includes(",")) {
                    shadowsVs ||= id === "vs";
                    shadowsCore ||= id === "core";
                }
            }
        }

        const assignMatch = /^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.+)$/.exec(line);
        if (assignMatch && !NON_CLIP_VARIABLES.has(assignMatch[1]) && !importedNames.has(assignMatch[1])) {
            vars.add(assignMatch[1]);
            lastAssignedVar = assignMatch[1];
            if (cursorLine > 0 && isLikelyPipelineVarAssignment(assignMatch[1], assignMatch[2])) {
                if (lineNum < cursorLine) {
                    lastPipelineVarBeforeCursor = assignMatch[1];
                } else if (lineNum > cursorLine && firstDownstreamPipelineLine === 0) {
                    firstDownstreamPipelineLine = lineNum;
                }
            }
        }
    }

    const resolvedOutputLine = outputLine || firstOutputLine;
    const hasDownstreamPipelineVar = firstDownstreamPipelineLine > 0
        && (resolvedOutputLine === 0 || firstDownstreamPipelineLine < resolvedOutputLine);

    return {
        vars,
        boundNames,
        importedNames,
        importedModules,
        importedSymbols,
        hasCore,
        shadowsVs,
        shadowsCore,
        lastImportLine,
        outputLine: resolvedOutputLine,
        activeVar: outputVar || firstOutputVar || lastAssignedVar || "clip",
        lastPipelineVarBeforeCursor,
        hasDownstreamPipelineVar
    };
}

function parseVapourSynthChain(token, clipInfo) {
    if (!token) {
        return null;
    }

    const segments = token.split(".");
    if (segments[0] === "vs") {
        if (segments.length >= 2 && segments[1] === "core") {
            return {
                mode: "core",
                raw: token,
                normalizedSegments: ["core", ...segments.slice(2)]
            };
        }
        return {
            mode: "vs",
            raw: token,
            normalizedSegments: segments
        };
    }

    if (segments[0] === "core") {
        return {
            mode: "core",
            raw: token,
            normalizedSegments: segments
        };
    }

    if (clipInfo?.vars?.has(segments[0]) && !clipInfo.importedNames?.has(segments[0])) {
        return {
            mode: "clip",
            rootVar: segments[0],
            raw: token,
            normalizedSegments: segments
        };
    }

    return null;
}

function getChainTokenBeforeCursor(model, position) {
    const lineText = model.getLineContent(position.lineNumber).slice(0, position.column - 1);
    let index = lineText.length - 1;

    while (index >= 0 && /[\w.]/.test(lineText[index])) {
        index -= 1;
    }

    return lineText.slice(index + 1);
}

function getChainTokenAtPosition(model, position) {
    const lineText = model.getLineContent(position.lineNumber);
    let start = Math.max(0, position.column - 1);
    let end = start;
    while (start > 0 && /[\w.]/.test(lineText[start - 1])) {
        start -= 1;
    }
    while (end < lineText.length && /[\w]/.test(lineText[end])) {
        end += 1;
    }
    return {
        token: lineText.slice(start, end),
        startColumn: start + 1,
        endColumn: end + 1
    };
}

function resolveVapourSynthFunctionFromChain(chainText, clipInfo) {
    const parsed = parseVapourSynthChain(chainText, clipInfo);
    if (!parsed) {
        return null;
    }

    const segs = parsed.normalizedSegments;
    if ((parsed.mode === "core" || parsed.mode === "clip") && segs.length >= 3) {
        const ns = segs[1];
        const fn = segs[2];
        const descriptor = languageFeatureIndex.functionMap.get(`core.${ns}.${fn}`);
        if (descriptor) {
            return {
                descriptor,
                isChained: parsed.mode === "clip"
            };
        }
    }

    return null;
}

function findEnclosingCallContext(model, position, clipInfo) {
    const startLine = Math.max(1, position.lineNumber - 8);
    let text = "";
    for (let l = startLine; l < position.lineNumber; l++) {
        text += model.getLineContent(l) + "\n";
    }
    text += model.getLineContent(position.lineNumber).slice(0, position.column - 1);

    let parenDepth = 0;
    let bracketDepth = 0;
    let braceDepth = 0;
    let openParenIdx = -1;
    let inQuote = null;

    for (let i = text.length - 1; i >= 0; i--) {
        const ch = text[i];
        if (inQuote) {
            if (ch === inQuote && text[i - 1] !== "\\") {
                inQuote = null;
            }
            continue;
        }
        if (ch === '"' || ch === "'") {
            inQuote = ch;
            continue;
        }
        if (ch === ")") parenDepth++;
        else if (ch === "(") {
            if (parenDepth === 0) {
                openParenIdx = i;
                break;
            }
            parenDepth--;
        } else if (ch === "]") bracketDepth++;
        else if (ch === "[") bracketDepth = Math.max(0, bracketDepth - 1);
        else if (ch === "}") braceDepth++;
        else if (ch === "{") braceDepth = Math.max(0, braceDepth - 1);
    }

    if (openParenIdx < 0) {
        return null;
    }

    let calleeEnd = openParenIdx;
    while (calleeEnd > 0 && /\s/.test(text[calleeEnd - 1])) {
        calleeEnd--;
    }
    let calleeStart = calleeEnd;
    while (calleeStart > 0 && /[\w.]/.test(text[calleeStart - 1])) {
        calleeStart--;
    }
    const calleeChain = text.slice(calleeStart, calleeEnd);
    const argsText = text.slice(openParenIdx + 1);

    let argIndex = 0;
    let dParen = 0;
    let dBrack = 0;
    let dBrace = 0;
    let q = null;
    const argSegments = [];
    let segStart = 0;

    for (let i = 0; i < argsText.length; i++) {
        const ch = argsText[i];
        if (q) {
            if (ch === "\\" && i + 1 < argsText.length) {
                i++;
                continue;
            }
            if (ch === q) q = null;
            continue;
        }
        if (ch === '"' || ch === "'") {
            q = ch;
        } else if (ch === "(") dParen++;
        else if (ch === ")") dParen = Math.max(0, dParen - 1);
        else if (ch === "[") dBrack++;
        else if (ch === "]") dBrack = Math.max(0, dBrack - 1);
        else if (ch === "{") dBrace++;
        else if (ch === "}") dBrace = Math.max(0, dBrace - 1);
        else if (ch === "," && dParen === 0 && dBrack === 0 && dBrace === 0) {
            argSegments.push(argsText.slice(segStart, i));
            segStart = i + 1;
            argIndex++;
        }
    }
    const currentSegment = argsText.slice(segStart);
    const usedKwargs = new Set();
    for (const seg of argSegments) {
        const m = /^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=/.exec(seg);
        if (m) usedKwargs.add(m[1]);
    }

    const eqMatch = /^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)$/s.exec(currentSegment);
    const currentKwargName = eqMatch ? eqMatch[1] : null;
    const currentValuePrefix = eqMatch ? eqMatch[2] : "";
    const isKeywordNamePosition = !eqMatch && /^\s*[A-Za-z0-9_]*$/.test(currentSegment);

    const resolved = resolveVapourSynthFunctionFromChain(calleeChain, clipInfo);
    return {
        calleeChain,
        resolved,
        argIndex,
        usedKwargs,
        currentKwargName,
        currentValuePrefix,
        isKeywordNamePosition,
        isValuePosition: Boolean(eqMatch)
    };
}

const PARAMETER_VALUE_PRESETS = {
    matrix_in_s: ['"709"', '"2020ncl"', '"170m"', '"470bg"', '"fcc"', '"rgb"'],
    matrix_s: ['"709"', '"2020ncl"', '"170m"', '"470bg"', '"fcc"', '"rgb"'],
    transfer_in_s: ['"709"', '"st2084"', '"std-b67"', '"linear"', '"srgb"', '"601"'],
    transfer_s: ['"709"', '"st2084"', '"std-b67"', '"linear"', '"srgb"', '"601"'],
    primaries_in_s: ['"709"', '"2020"', '"170m"', '"470bg"', '"display-p3"'],
    primaries_s: ['"709"', '"2020"', '"170m"', '"470bg"', '"display-p3"'],
    range_in_s: ['"limited"', '"full"'],
    range_s: ['"limited"', '"full"'],
    chromaloc_in_s: ['"left"', '"center"', '"top_left"'],
    chromaloc_s: ['"left"', '"center"', '"top_left"'],
    format: ["vs.YUV420P8", "vs.YUV420P10", "vs.YUV420P16", "vs.YUV444P16", "vs.RGB24", "vs.RGBS", "vs.GRAY8", "vs.GRAY16"],
    dmode: ["3", "6", "7", "0", "1"]
};

function createParameterSuggestions(callContext, range) {
    if (!callContext?.resolved) {
        return [];
    }

    const { descriptor, isChained } = callContext.resolved;
    const params = normalizeArray(descriptor.parameters);

    if (callContext.isValuePosition && callContext.currentKwargName) {
        const presets = PARAMETER_VALUE_PRESETS[callContext.currentKwargName];
        if (!presets) {
            return [];
        }
        const trimmedVal = (callContext.currentValuePrefix ?? "").trimStart();
        const insideQuote = trimmedVal.startsWith('"') || trimmedVal.startsWith("'");
        return presets.map((val, idx) => {
            const isQuotedPreset = (val.startsWith('"') && val.endsWith('"')) || (val.startsWith("'") && val.endsWith("'"));
            const textToInsert = insideQuote && isQuotedPreset ? val.slice(1, -1) : val;
            return {
                label: textToInsert,
                kind: monaco.languages.CompletionItemKind.EnumMember,
                detail: `${callContext.currentKwargName} preset`,
                insertText: textToInsert,
                sortText: `00-${String(idx).padStart(2, "0")}-${textToInsert}`,
                range
            };
        });
    }

    if (!callContext.isKeywordNamePosition) {
        return [];
    }

    const suggestions = [];
    for (let i = 0; i < params.length; i++) {
        const param = params[i];
        if (i === 0 && isChained && (param.name === "clip" || param.name === "clips" || param.name === "input")) {
            continue;
        }
        if (param.label.startsWith("*") || callContext.usedKwargs.has(param.name)) {
            continue;
        }
        suggestions.push({
            label: `${param.name}=`,
            kind: monaco.languages.CompletionItemKind.Field,
            detail: param.label,
            documentation: descriptor.signatureLabel,
            insertText: `${param.name}=`,
            filterText: param.name,
            sortText: `00-${String(i).padStart(2, "0")}-${param.name}`,
            range
        });
    }

    return suggestions;
}

function createVsConstantSuggestions(prefix, range) {
    const items = [];
    if (matchesPrefix("core", prefix)) {
        items.push({
            label: "core",
            kind: monaco.languages.CompletionItemKind.Property,
            detail: "VapourSynth Core singleton",
            insertText: "core",
            sortText: "0-core",
            range
        });
    }
    if (matchesPrefix("VideoNode", prefix)) {
        items.push({
            label: "VideoNode",
            kind: monaco.languages.CompletionItemKind.Class,
            detail: "VapourSynth VideoNode",
            insertText: "VideoNode",
            sortText: "0-VideoNode",
            range
        });
    }
    for (const c of languageFeatureIndex.vsConstants) {
        if (!matchesPrefix(c.name, prefix)) continue;
        items.push({
            label: c.name,
            kind: c.kind === "enumMember"
                ? monaco.languages.CompletionItemKind.EnumMember
                : monaco.languages.CompletionItemKind.Constant,
            detail: c.detail,
            documentation: c.documentation,
            insertText: c.name,
            filterText: c.name,
            sortText: `1-${c.name}`,
            range
        });
    }
    return items;
}

function createClipMemberSuggestions(prefix, range) {
    const items = [];
    for (const m of languageFeatureIndex.videoNodeMembers) {
        if (!matchesPrefix(m.name, prefix)) continue;
        items.push({
            label: m.name,
            kind: m.kind === "method"
                ? monaco.languages.CompletionItemKind.Method
                : monaco.languages.CompletionItemKind.Property,
            detail: m.detail,
            documentation: m.documentation,
            insertText: m.name,
            sortText: `0-${m.name}`,
            range
        });
    }

    for (const ns of languageFeatures.namespaces) {
        if (!matchesPrefix(ns.name, prefix)) continue;
        items.push({
            label: ns.name,
            kind: monaco.languages.CompletionItemKind.Module,
            detail: ns.identifier || ns.displayName,
            documentation: ns.displayName || "",
            insertText: ns.name,
            sortText: `1-${ns.name}`,
            range
        });
    }

    return items;
}

function createEncodingSnippets(model, position, range, clipInfo) {
    const lineBefore = model.getLineContent(position.lineNumber).slice(0, position.column - 1);
    if (/[.\(\[,=]\s*[\w]*$/.test(lineBefore) && !/^\s*[\w]*$/.test(lineBefore)) {
        return [];
    }

    const isMidPipeline = Boolean(
        clipInfo.lastPipelineVarBeforeCursor
        && (clipInfo.outputLine === 0 || position.lineNumber < clipInfo.outputLine)
        && (clipInfo.hasDownstreamPipelineVar
            || (clipInfo.outputLine > position.lineNumber && clipInfo.lastPipelineVarBeforeCursor !== clipInfo.activeVar))
    );
    const v = isMidPipeline
        ? clipInfo.lastPipelineVarBeforeCursor
        : (clipInfo.activeVar || "clip");
    const has = (name) => !languageFeatures.isRuntimeReady
        || (name.startsWith("core.")
            ? languageFeatureIndex.functionMap.has(name)
            : languageFeatureIndex.templateSymbols.has(name));
    const vsAlias = clipInfo.importedModules?.get("vapoursynth") || "vs";
    const hasVsImport = clipInfo.importedModules?.has("vapoursynth") === true;
    const needsBaseClip = clipInfo.vars.size === 0;
    const baseClipStub = `${v} = core.std.BlankClip(width=1920, height=1080, format=${vsAlias}.YUV420P8)\n`;
    const sourceTemplates = [
        ["lsmas", "LSMAS", "core.lsmas.LWLibavSource"],
        ["ffms2", "FFMS2", "core.ffms2.Source"],
        ["bestsource", "BestSource", "core.bs.VideoSource"]
    ];
    const sources = sourceTemplates.map(([label, symbol, backend]) => {
        const missing = [`vssource.${symbol}`, backend].filter((item) => !has(item));
        const importer = clipInfo.importedModules?.get("vssource") || "vss";
        return {
            label,
            detail: `vssource.${symbol}`,
            ready: missing.length === 0,
            req: missing.join(", "),
            moduleImport: ["vssource", "vss"],
            body: `\${1:src} = ${importer}.${symbol}().source(r"\${2:source.mkv}", bits=None)`
        };
    });
    const defs = [
        ...(videoSourceLoader ? [{
            label: "vsinit",
            detail: editorLanguage === "zh" ? "VapourSynth 脚本骨架" : "VapourSynth Script",
            ready: sourceTemplates.some(([, , backend]) => has(backend)),
            req: sourceTemplates.map(([, , backend]) => backend).join(" / "),
            body: `from vstools import core\n\n${videoSourceLoader}\n\nfile = r"\${1:source.mkv}"\nsrc = _flowencode_load_video(file)\n\${0}\nsrc.set_output()`
        }] : []),
        ...sources,
        ...filterTemplates.map((template) => {
            const required = [...(template.requires || [])];
            if (template.symbol) required.push(`${template.module}.${template.symbol}`);
            const missing = required.filter((item) => !has(item));
            const alias = clipInfo.importedModules?.get(template.module) || template.alias || "";
            const importedName = `${template.module}.${template.symbol}`;
            const importedSymbol = clipInfo.importedSymbols?.get(importedName);
            let symbol = importedSymbol || template.symbol || "";
            const nameInUse = (name) => clipInfo.boundNames.has(name);
            if (template.symbol && !importedSymbol && nameInUse(symbol)) {
                symbol = `jet_${template.symbol}`;
                for (let suffix = 2; nameInUse(symbol); suffix++) symbol = `jet_${template.symbol}${suffix}`;
            }
            const rawCode = [...(template.setup || []), template.expression].join("\n");
            const usesFilteredClip = rawCode.includes("{filtered}");
            const reservedNames = new Set(clipInfo.boundNames);
            reservedNames.add(v);
            if (vsAlias) reservedNames.add(vsAlias);
            if (alias) reservedNames.add(alias);
            if (symbol) reservedNames.add(symbol);
            if (usesFilteredClip) reservedNames.add("flt");
            const outputVar = template.output ? resolveUniqueVariableName(template.output, reservedNames) : v;
            reservedNames.add(outputVar);
            let temp = `${v}_work`;
            for (let suffix = 2; reservedNames.has(temp); suffix++) temp = `${v}_work${suffix}`;
            const statements = [...(template.setup || []), `${outputVar} = ${template.expression}`];
            const code = statements.join("\n");
            const expanded = code
                .replaceAll("{clip}", v)
                .replaceAll("{temp}", temp)
                .replaceAll("{filtered}", "flt")
                .replaceAll("{alias}", alias)
                .replaceAll("{symbol}", symbol)
                .replace(/\bvs\./g, `${vsAlias}.`)
                .replace(/\{(\d+:[^{}]*)\}/g, (_, placeholder) => "$" + "{" + placeholder + "}");
            const seed = usesFilteredClip && !clipInfo.vars.has("flt") ? `flt = ${v}\n` : "";
            const comments = (template.comments?.[editorLanguage] || []).map((line) => `# ${line}\n`).join("");
            return {
                label: template.id,
                detail: template[editorLanguage],
                ready: missing.length === 0,
                req: missing.join(", "),
                needsCore: code.includes("core."),
                needsVs: code.includes("vs."),
                usesActiveVar: true,
                output: outputVar !== v ? outputVar : null,
                moduleImport: template.alias ? [template.module, template.alias] : null,
                fromImport: template.symbol && !importedSymbol ? [template.module, template.symbol, symbol] : null,
                body: seed + comments + expanded
            };
        }),
        ...userSnippets.map((snippet) => {
            const rawLines = normalizeText(snippet.code).replace(/\r\n?/g, "\n").split("\n");
            const reservedNames = new Set(clipInfo.boundNames);
            reservedNames.add(v);
            if (vsAlias) reservedNames.add(vsAlias);
            const rawOutputVar = normalizeText(snippet.outputVariable).trim();
            const validOutputVar = /^[A-Za-z_][A-Za-z0-9_]*$/.test(rawOutputVar) ? rawOutputVar : null;
            const outputVar = validOutputVar
                ? resolveUniqueVariableName(validOutputVar, reservedNames)
                : null;
            const targetVar = outputVar || v;
            const lines = rawLines.map((line) => line.replaceAll("{clip}", v).replaceAll("{var}", v));
            if (outputVar && !lines.some((line) => line.includes("{target}"))) {
                let lastCodeIdx = -1;
                for (let idx = lines.length - 1; idx >= 0; idx--) {
                    const t = lines[idx].trim();
                    if (t && !t.startsWith("#")) {
                        lastCodeIdx = idx;
                        break;
                    }
                }
                if (lastCodeIdx >= 0) {
                    let stmtStartIdx = lastCodeIdx;
                    let balance = 0;
                    while (stmtStartIdx > 0) {
                        const stripped = lines[stmtStartIdx].replace(/#.*$/, "");
                        for (const ch of stripped) {
                            if (ch === "(" || ch === "[" || ch === "{") balance++;
                            else if (ch === ")" || ch === "]" || ch === "}") balance--;
                        }
                        const isIndented = lines[stmtStartIdx].length > lines[stmtStartIdx].trimStart().length;
                        if (balance < 0 || isIndented) {
                            stmtStartIdx--;
                            continue;
                        }
                        break;
                    }
                    const assignMatch = /^([ \t]*)([A-Za-z_][A-Za-z0-9_]*)\s*=(?!=)\s*(.+)$/.exec(lines[stmtStartIdx]);
                    if (assignMatch) {
                        lines[stmtStartIdx] = `${assignMatch[1]}${outputVar} = ${assignMatch[3]}`;
                    } else if (lines[stmtStartIdx].length === lines[stmtStartIdx].trimStart().length) {
                        lines[stmtStartIdx] = `${outputVar} = ${lines[stmtStartIdx]}`;
                    }
                }
            }
            let expanded = lines
                .map((line) => line.replaceAll("{target}", targetVar))
                .join("\n");
            const needsVs = /\bvs\./.test(expanded);
            if (needsVs && vsAlias && vsAlias !== "vs") {
                expanded = expanded.replace(/\bvs\./g, `${vsAlias}.`);
            }
            return {
                label: snippet.name,
                detail: editorLanguage === "zh" ? "我的片段" : "My Snippet",
                ready: true,
                req: "",
                isLiteralText: true,
                needsCore: expanded.includes("core."),
                needsVs,
                usesActiveVar: snippet.code.includes("{clip}") || snippet.code.includes("{var}"),
                output: outputVar && outputVar !== v ? outputVar : null,
                moduleImport: null,
                fromImport: null,
                rawImportLine: normalizeText(snippet.importLine).trim() || null,
                body: expanded
            };
        }),
        {
            label: "vscmp",
            detail: editorLanguage === "zh" ? "双路输出对比骨架" : "Two-Output Comparison",
            ready: true,
            usesActiveVar: true,
            body: clipInfo.vars.has("flt")
                ? `\${1:${v}}.set_output(0)\n\${2:flt}.set_output(1)`
                : `flt = ${v}\n\${1:${v}}.set_output(0)\n\${2:flt}.set_output(1)`
        }
    ];

    const prefix = getWordRange(position);
    const typed = model.getValueInRange(prefix).toLowerCase();
    const importInsertLine = clipInfo.lastImportLine > 0 ? clipInfo.lastImportLine + 1 : 1;

    return defs
        .filter((d) => typed.length === 0 || d.label.toLowerCase().startsWith(typed))
        .map((d) => {
            const missingHeaderLines = [];
            const needsRuntime = Boolean(d.needsCore || d.needsVs || (d.usesActiveVar && needsBaseClip));
            if (needsRuntime && !hasVsImport && (d.needsVs || !clipInfo.hasCore || (d.usesActiveVar && needsBaseClip))) {
                missingHeaderLines.push("import vapoursynth as vs");
            }
            if (d.moduleImport && !clipInfo.importedModules?.has(d.moduleImport[0])) {
                missingHeaderLines.push(`import ${d.moduleImport[0]} as ${d.moduleImport[1]}`);
            }
            if (d.fromImport) {
                const [module, original, alias] = d.fromImport;
                const suffix = alias === original ? "" : ` as ${alias}`;
                missingHeaderLines.push(`from ${module} import ${original}${suffix}`);
            }
            if (d.rawImportLine) {
                const alreadyImported = model.getLinesContent().some((line) => {
                    const t = line.trim();
                    return !t.startsWith("#") && t === d.rawImportLine;
                });
                if (!alreadyImported) {
                    missingHeaderLines.push(d.rawImportLine);
                }
            }
            if ((d.needsCore || (d.usesActiveVar && needsBaseClip)) && !clipInfo.hasCore) {
                missingHeaderLines.push(`core = ${vsAlias}.core`);
            }

            let insertText = d.usesActiveVar && needsBaseClip ? (baseClipStub + d.body) : d.body;
            const additionalTextEdits = [];

            if (missingHeaderLines.length > 0) {
                const headerBlock = missingHeaderLines.join("\n") + "\n";
                if (importInsertLine < position.lineNumber) {
                    additionalTextEdits.push({
                        range: new monaco.Range(importInsertLine, 1, importInsertLine, 1),
                        text: headerBlock
                    });
                } else {
                    insertText = headerBlock + insertText;
                }
            }

            if (d.output) {
                if (isMidPipeline) {
                    additionalTextEdits.push(...buildDownstreamRewriteEdits(model, position.lineNumber + 1, v, d.output));
                } else if (clipInfo.outputLine > position.lineNumber) {
                    const line = model.getLineContent(clipInfo.outputLine);
                    const outMatch = /^([ \t]*)([A-Za-z_][A-Za-z0-9_]*)\.set_output\s*\(/.exec(line);
                    if (outMatch && outMatch[2] === v) {
                        const startColumn = outMatch[1].length + 1;
                        additionalTextEdits.push({
                            range: new monaco.Range(clipInfo.outputLine, startColumn, clipInfo.outputLine, startColumn + v.length),
                            text: d.output
                        });
                    }
                }
            }

            const item = {
                label: d.label,
                kind: monaco.languages.CompletionItemKind.Snippet,
                detail: d.ready ? d.detail : `${d.detail} [${editorLanguage === "zh" ? "缺少" : "Missing"} ${d.req}]`,
                documentation: d.isLiteralText
                    ? insertText
                    : insertText.replace(/\$\{[0-9]+:([^}]*)\}/g, "$1").replace(/\$\{[0-9]+\}/g, ""),
                insertText,
                ...(d.isLiteralText ? {} : { insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet }),
                sortText: `${d.ready ? "2" : "8"}-${d.label}`,
                range
            };
            if (additionalTextEdits.length > 0) {
                item.additionalTextEdits = additionalTextEdits;
            }
            return item;
        });
}

function buildMemberDocumentation(member) {
    const lines = [];
    if (member.documentation) {
        lines.push(member.documentation);
    }
    if (member.detail) {
        lines.push(`\`${member.detail}\``);
    }

    return lines.join("\n\n");
}

function createRootMemberSuggestions(prefix, range) {
    return languageFeatureIndex.rootMembers
        .filter((member) => matchesPrefix(member.name, prefix))
        .map((member) => ({
            label: member.name,
            kind: member.kind === "namespace"
                ? monaco.languages.CompletionItemKind.Module
                : member.kind === "method"
                    ? monaco.languages.CompletionItemKind.Function
                    : monaco.languages.CompletionItemKind.Property,
            detail: member.detail,
            documentation: buildMemberDocumentation(member),
            insertText: member.name,
            filterText: member.name,
            sortText: `${member.kind === "namespace" ? "0" : "1"}-${member.name}`,
            range
        }));
}

function createNamespaceFunctionSuggestions(namespaceName, prefix, range) {
    const namespaceItem = languageFeatureIndex.namespaceMap.get(namespaceName);
    if (!namespaceItem) {
        return [];
    }

    return namespaceItem.functions
        .filter((functionItem) => matchesPrefix(functionItem.name, prefix))
        .map((functionItem) => ({
            label: functionItem.name,
            kind: monaco.languages.CompletionItemKind.Function,
            detail: functionItem.signatureLabel,
            documentation: functionItem.documentation || namespaceItem.displayName,
            insertText: functionItem.name,
            filterText: functionItem.name,
            sortText: `0-${functionItem.name}`,
            range
        }));
}

function isAuthoritativeVsChain(token, clipInfo) {
    if (languageFeatures.isRuntimeReady !== true || clipInfo.shadowsVs
        || (token.startsWith("core.") && clipInfo.shadowsCore)) return false;
    if (/^(?:vs|(?:vs\.)?core)\.\w*$/.test(token) && token !== "vs.core") return true;
    const match = /^(?:vs\.)?core\.([A-Za-z_]\w*)\.\w*$/.exec(token);
    return !!match && languageFeatureIndex.namespaceMap.has(match[1]);
}

function provideVapourSynthCompletions(model, position) {
    if (!languageFeatures.isRuntimeReady) {
        return { suggestions: [] };
    }

    const clipInfo = collectModelClipVariables(model, position.lineNumber);
    const range = getWordRange(position);
    const token = getChainTokenBeforeCursor(model, position);
    const chain = parseVapourSynthChain(token, clipInfo);

    if (chain) {
        const segments = chain.normalizedSegments;
        const beforeChain = model.getLineContent(position.lineNumber).slice(0, position.column - 1 - token.length);
        const authoritative = isAuthoritativeVsChain(token, clipInfo)
            && !/['"#.(]/.test(beforeChain)
            && !findEnclosingCallContext(model, position, clipInfo);
        if (chain.mode === "vs") {
            if (segments.length <= 2) {
                return { isAuthoritativeVsChain: authoritative, suggestions: createVsConstantSuggestions(segments[1] ?? "", range) };
            }
            return { suggestions: [] };
        }

        if (chain.mode === "core") {
            if (segments.length <= 2) {
                return { isAuthoritativeVsChain: authoritative, suggestions: createRootMemberSuggestions(segments[1] ?? "", range) };
            }
            return { isAuthoritativeVsChain: authoritative, suggestions: createNamespaceFunctionSuggestions(segments[1], segments[2] ?? "", range) };
        }

        if (chain.mode === "clip") {
            if (segments.length <= 2) {
                return { suggestions: createClipMemberSuggestions(segments[1] ?? "", range) };
            }
            return { suggestions: createNamespaceFunctionSuggestions(segments[1], segments[2] ?? "", range) };
        }
    }

    const callContext = findEnclosingCallContext(model, position, clipInfo);
    const paramSuggestions = createParameterSuggestions(callContext, range);
    if (paramSuggestions.length > 0) {
        return { suggestions: paramSuggestions };
    }

    return {
        suggestions: createEncodingSnippets(model, position, range, clipInfo)
    };
}

function buildLocalSignatureHelp(model, position) {
    if (!languageFeatures.isRuntimeReady) {
        return null;
    }

    const clipInfo = collectModelClipVariables(model, position.lineNumber);
    const callContext = findEnclosingCallContext(model, position, clipInfo);
    if (!callContext?.resolved) {
        return null;
    }

    const { descriptor, isChained } = callContext.resolved;
    const allParams = normalizeArray(descriptor.parameters);
    const visibleParams = isChained && allParams.length > 0
        && (allParams[0].name === "clip" || allParams[0].name === "clips" || allParams[0].name === "input")
        ? allParams.slice(1)
        : allParams;

    let activeParam = callContext.argIndex;
    if (callContext.currentKwargName) {
        const kwIdx = visibleParams.findIndex((p) => p.name === callContext.currentKwargName);
        if (kwIdx >= 0) {
            activeParam = kwIdx;
        }
    }
    if (visibleParams.length > 0) {
        activeParam = Math.max(0, Math.min(activeParam, visibleParams.length - 1));
    } else {
        activeParam = 0;
    }

    const label = `${descriptor.namespaceName}.${descriptor.name}(${visibleParams.map((p) => p.label).join(", ")})`;
    return {
        value: {
            signatures: [{
                label,
                documentation: descriptor.documentation || descriptor.namespaceDisplayName || "",
                parameters: visibleParams.map((p) => ({
                    label: p.label,
                    documentation: p.documentation || ""
                }))
            }],
            activeSignature: 0,
            activeParameter: activeParam
        },
        dispose() {}
    };
}

async function providePythonSignatureHelp(model, position, cancellationToken, context) {
    const local = buildLocalSignatureHelp(model, position);
    if (local) {
        return local;
    }

    try {
        const lsp = await requestLanguageFeature(
            "signatureHelp",
            buildLanguageRequestPayload(model, position, {
                triggerCharacter: normalizeText(context?.triggerCharacter)
            }),
            cancellationToken);
        if (lsp && Array.isArray(lsp.signatures) && lsp.signatures.length > 0) {
            return {
                value: {
                    signatures: lsp.signatures.map((sig) => ({
                        label: sig.label ?? "",
                        documentation: sig.documentation ?? "",
                        parameters: normalizeArray(sig.parameters).map((p) => ({
                            label: p.label ?? "",
                            documentation: p.documentation ?? ""
                        }))
                    })),
                    activeSignature: Number(lsp.activeSignature ?? 0),
                    activeParameter: Number(lsp.activeParameter ?? 0)
                },
                dispose() {}
            };
        }
    } catch {
    }

    return null;
}

function buildLocalHover(model, position) {
    if (!languageFeatures.isRuntimeReady) {
        return null;
    }

    const clipInfo = collectModelClipVariables(model, position.lineNumber);
    const { token, startColumn, endColumn } = getChainTokenAtPosition(model, position);
    if (!token) {
        return null;
    }

    const parsed = parseVapourSynthChain(token, clipInfo);
    if (!parsed) {
        return null;
    }

    const range = new monaco.Range(position.lineNumber, startColumn, position.lineNumber, endColumn);
    const segs = parsed.normalizedSegments;

    if (parsed.mode === "vs" && segs.length === 2) {
        const c = languageFeatureIndex.vsConstantMap.get(segs[1]);
        if (c) {
            return {
                range,
                contents: [
                    { value: `\`\`\`python\nvs.${c.name}  # ${c.detail}\n\`\`\`` },
                    { value: c.documentation || "" }
                ]
            };
        }
    }

    if ((parsed.mode === "core" || parsed.mode === "clip") && segs.length === 2) {
        if (parsed.mode === "clip") {
            const member = languageFeatureIndex.videoNodeMemberMap.get(segs[1]);
            if (member) {
                return {
                    range,
                    contents: [
                        { value: `\`\`\`python\nVideoNode.${member.detail}\n\`\`\`` },
                        { value: member.documentation || "" }
                    ]
                };
            }
        }
        const ns = languageFeatureIndex.namespaceMap.get(segs[1]);
        if (ns) {
            return {
                range,
                contents: [
                    { value: `**VapourSynth Plugin** \`${ns.name}\`` },
                    { value: `${ns.displayName || ns.name} (${ns.functions.length} functions)` }
                ]
            };
        }
    }

    if ((parsed.mode === "core" || parsed.mode === "clip") && segs.length >= 3) {
        const desc = languageFeatureIndex.functionMap.get(`core.${segs[1]}.${segs[2]}`);
        if (desc) {
            const ret = desc.returnType ? ` -> ${desc.returnType}` : "";
            return {
                range,
                contents: [
                    { value: `\`\`\`python\n${desc.qualifiedName}(${normalizeArray(desc.parameters).map((p) => p.label).join(", ")})${ret}\n\`\`\`` },
                    { value: desc.documentation || desc.namespaceDisplayName || "" }
                ]
            };
        }
    }

    return null;
}

async function providePythonHover(model, position, cancellationToken) {
    const local = buildLocalHover(model, position);
    if (local) {
        return local;
    }

    try {
        const lsp = await requestLanguageFeature(
            "hover",
            buildLanguageRequestPayload(model, position),
            cancellationToken);
        if (lsp && typeof lsp.contents === "string" && lsp.contents.trim().length > 0) {
            return {
                contents: [{ value: lsp.contents }]
            };
        }
    } catch {
    }

    return null;
}

async function providePythonCompletions(model, position, context, cancellationToken) {
    const { suggestions: staticSuggestions, isAuthoritativeVsChain } = provideVapourSynthCompletions(model, position);
    if (isAuthoritativeVsChain && staticSuggestions.length > 0) {
        return { suggestions: staticSuggestions };
    }
    let lspSuggestions = [];

    try {
        const timeoutMs = staticSuggestions.length > 0 ? 350 : 1200;
        const lspItems = await requestLanguageFeature(
            "completion",
            buildLanguageRequestPayload(model, position, {
                triggerCharacter: normalizeText(context?.triggerCharacter)
            }),
            cancellationToken,
            { timeoutMs, timeoutValue: [] });

        lspSuggestions = mapLspCompletionItems(lspItems, getWordRange(position));
    } catch {
    }

    return {
        suggestions: mergeCompletionSuggestions(staticSuggestions, lspSuggestions)
    };
}

function collectSafePythonIdentifierEdits(model, oldName, newName) {
    const edits = [];
    if (!oldName || !newName || oldName === newName
        || !/^[A-Za-z_][A-Za-z0-9_]*$/.test(newName)
        || PYTHON_KEYWORDS.has(newName)) {
        return edits;
    }

    const lineCount = model.getLineCount();
    let tripleQuote = null;
    let parenDepth = 0;

    for (let lineNum = 1; lineNum <= lineCount; lineNum++) {
        const line = model.getLineContent(lineNum);
        let i = 0;
        let activeQuote = null;

        while (i < line.length) {
            if (tripleQuote) {
                if (line.startsWith(tripleQuote, i)) {
                    tripleQuote = null;
                    i += 3;
                } else {
                    i++;
                }
                continue;
            }

            const ch = line[i];
            if (activeQuote) {
                if (ch === "\\") {
                    i += 2;
                    continue;
                }
                if (ch === activeQuote) {
                    activeQuote = null;
                }
                i++;
                continue;
            }

            if (ch === "#") {
                break;
            }

            if (line.startsWith('"""', i) || line.startsWith("'''", i)) {
                tripleQuote = line.slice(i, i + 3);
                i += 3;
                continue;
            }

            if (ch === '"' || ch === "'") {
                activeQuote = ch;
                i++;
                continue;
            }

            if (ch === "(" || ch === "[" || ch === "{") {
                parenDepth++;
                i++;
                continue;
            }

            if (ch === ")" || ch === "]" || ch === "}") {
                parenDepth = Math.max(0, parenDepth - 1);
                i++;
                continue;
            }

            if (/[A-Za-z_]/.test(ch)) {
                let start = i;
                while (i < line.length && /[A-Za-z0-9_]/.test(line[i])) {
                    i++;
                }
                const ident = line.slice(start, i);
                if (ident === oldName) {
                    const prevNonWs = line.slice(0, start).trimEnd();
                    const isMemberAccess = prevNonWs.endsWith(".");
                    const rest = line.slice(i).trimStart();
                    const isKeywordArgName = parenDepth > 0 && rest.startsWith("=") && !rest.startsWith("==");
                    if (!isMemberAccess && !isKeywordArgName) {
                        edits.push({
                            resource: model.uri,
                            versionId: model.getVersionId(),
                            textEdit: {
                                range: new monaco.Range(lineNum, start + 1, lineNum, i + 1),
                                text: newName
                            }
                        });
                    }
                }
                continue;
            }

            i++;
        }
    }

    return edits;
}

function applySmartDocumentEdit(payload) {
    if (!editorInstance || !editorModel || typeof monaco === "undefined") {
        return false;
    }

    const nextText = typeof payload?.text === "string" ? payload.text : null;
    if (nextText === null) {
        return false;
    }

    const revealLine = Math.max(1, Number(payload?.revealLine ?? 1));
    editorInstance.pushUndoStop();
    editorInstance.executeEdits("flowencode-smart-edit", [{
        range: editorModel.getFullModelRange(),
        text: nextText,
        forceMoveMarkers: true
    }]);
    editorInstance.pushUndoStop();

    const clampedLine = Math.min(revealLine, editorModel.getLineCount());
    editorInstance.setPosition({ lineNumber: clampedLine, column: 1 });
    editorInstance.revealLineInCenterIfOutsideViewport(clampedLine);
    queueBufferBroadcast();
    return true;
}

function registerLanguageProviders() {
    monaco.languages.registerCompletionItemProvider("python", {
        triggerCharacters: [".", "(", ",", "="],
        provideCompletionItems(model, position, context, cancellationToken) {
            return providePythonCompletions(model, position, context, cancellationToken);
        }
    });

    monaco.languages.registerSignatureHelpProvider("python", {
        signatureHelpTriggerCharacters: ["(", ","],
        signatureHelpRetriggerCharacters: [","],
        provideSignatureHelp(model, position, cancellationToken, context) {
            return providePythonSignatureHelp(model, position, cancellationToken, context);
        }
    });

    monaco.languages.registerHoverProvider("python", {
        provideHover(model, position, cancellationToken) {
            return providePythonHover(model, position, cancellationToken);
        }
    });

    monaco.languages.registerCodeActionProvider("python", {
        provideCodeActions(model, range) {
            const actions = [];
            for (const diag of latestDiagnostics) {
                const hasReplace = Boolean(diag.suggestedReplacement);
                const hasInsert = Boolean(diag.quickFixInsertText);
                if (!hasReplace && !hasInsert) {
                    continue;
                }
                const diagRange = new monaco.Range(
                    Math.max(1, diag.startLine ?? 1),
                    Math.max(1, diag.startColumn ?? 1),
                    Math.max(1, diag.endLine ?? diag.startLine ?? 1),
                    Math.max(1, diag.endColumn ?? diag.startColumn ?? 1));
                if (!monaco.Range.areIntersectingOrTouching(range, diagRange)) {
                    continue;
                }

                const editRange = hasInsert
                    ? (() => {
                        const targetLine = Math.max(1, Math.min(Number(diag.quickFixInsertLine ?? 1), model.getLineCount() + 1));
                        if (targetLine > model.getLineCount()) {
                            const lastLine = model.getLineCount();
                            const lastCol = model.getLineMaxColumn(lastLine);
                            return new monaco.Range(lastLine, lastCol, lastLine, lastCol);
                        }
                        return new monaco.Range(targetLine, 1, targetLine, 1);
                    })()
                    : diagRange;
                const editText = hasInsert
                    ? (Number(diag.quickFixInsertLine ?? 1) > model.getLineCount() ? "\n" + diag.quickFixInsertText : diag.quickFixInsertText)
                    : diag.suggestedReplacement;

                actions.push({
                    title: diag.quickFixTitle || (hasInsert ? "Insert import" : ("Replace with '" + diag.suggestedReplacement + "'")),
                    kind: "quickfix",
                    isPreferred: true,
                    edit: {
                        edits: [{
                            resource: model.uri,
                            versionId: model.getVersionId(),
                            textEdit: {
                                range: editRange,
                                text: editText
                            }
                        }]
                    }
                });
            }
            return { actions, dispose() {} };
        }
    });

    monaco.languages.registerRenameProvider("python", {
        resolveRenameLocation(model, position) {
            const word = model.getWordAtPosition(position);
            if (!word || !/^[A-Za-z_][A-Za-z0-9_]*$/.test(word.word) || PYTHON_KEYWORDS.has(word.word)) {
                return { rejectReason: "Cannot rename this token." };
            }
            const beforeWord = model.getLineContent(position.lineNumber).slice(0, word.startColumn - 1).trimEnd();
            if (beforeWord.endsWith(".")) {
                return { rejectReason: "Cannot rename a member attribute." };
            }
            return {
                range: new monaco.Range(position.lineNumber, word.startColumn, position.lineNumber, word.endColumn),
                text: word.word
            };
        },
        provideRenameEdits(model, position, newName) {
            const word = model.getWordAtPosition(position);
            if (!word) {
                return { edits: [] };
            }
            return {
                edits: collectSafePythonIdentifierEdits(model, word.word, newName)
            };
        }
    });
}

function createEditor() {
    const editorLineHeight = 22;
    const editorBottomPaddingLines = 10;

    editorModel = monaco.editor.createModel(
        "",
        "python",
        monaco.Uri.parse("inmemory:///vapoursynth/current.vpy"));

    editorInstance = monaco.editor.create(editorContainer, {
        model: editorModel,
        automaticLayout: true,
        tabSize: 4,
        indentSize: 4,
        insertSpaces: true,
        detectIndentation: false,
        // Use the textarea clipboard path and skip synchronous HTML generation on copy.
        editContext: false,
        copyWithSyntaxHighlighting: false,
        fontFamily: "Cascadia Code, Consolas, SFMono-Regular, monospace",
        fontSize: 14,
        lineHeight: editorLineHeight,
        cursorBlinking: "solid",
        smoothScrolling: true,
        scrollBeyondLastLine: false,
        padding: {
            top: 8,
            bottom: editorLineHeight * editorBottomPaddingLines
        },
        minimap: { enabled: false },
        folding: true,
        glyphMargin: true,
        lineNumbersMinChars: 4,
        renderWhitespace: "selection",
        renderLineHighlight: "all",
        roundedSelection: false,
        colorDecorators: false,
        wordWrap: "off",
        bracketPairColorization: { enabled: true },
        guides: {
            indentation: true,
            highlightActiveIndentation: true,
            bracketPairs: true
        },
        matchBrackets: "always",
        autoClosingBrackets: "always",
        autoClosingQuotes: "always",
        autoSurround: "languageDefined",
        quickSuggestions: {
            other: true,
            comments: false,
            strings: false
        },
        suggestOnTriggerCharacters: true,
        acceptSuggestionOnEnter: "smart",
        parameterHints: { enabled: true },
        renderValidationDecorations: "on",
        contextmenu: true,
        overviewRulerLanes: 2,
        hideCursorInOverviewRuler: false,
        overviewRulerBorder: false,
        stickyScroll: {
            enabled: false
        }
    });

    registerLanguageProviders();
    registerHostCommands();

    editorModel.onDidChangeContent(() => {
        if (suppressModelEvents) {
            return;
        }

        queueBufferBroadcast();
    });

    editorInstance.onDidChangeCursorPosition(() => {
        queueCursorBroadcast();
    });

    editorInstance.onDidFocusEditorText(() => {
        queueCursorBroadcast();
    });

    editorInstance.onDidBlurEditorText(() => {
        queueCursorBroadcast();
    });

    applyTheme();
    loadDocument({
        text: pendingDocumentText,
        filePath: pendingDocumentFilePath
    }, {
        broadcastState: false
    });
    postMessage({ type: "ready" });
}

window.MonacoEnvironment = {
    baseUrl: "./vendor/monaco/vs"
};

function getSelectedText() {
    if (!editorInstance || !editorModel) {
        return "";
    }

    const selection = editorInstance.getSelection();
    if (!selection || selection.isEmpty()) {
        return "";
    }

    return editorModel.getValueInRange(selection);
}

function loadUserSnippets(snippets) {
    userSnippets = normalizeArray(snippets)
        .filter((item) => item && typeof item.name === "string" && typeof item.code === "string");
    return true;
}

window.vsWorkspaceHost = {
    applyHostTheme,
    applyDiagnostics,
    applySmartDocumentEdit,
    captureStateJson,
    executeCommand,
    getSelectedText,
    revealLine,
    insertSnippet,
    insertText,
    loadDocument,
    loadLanguageFeatures,
    loadUserSnippets,
    resolveLanguageRequest
};

window.addEventListener("error", (event) => {
    postMessage({
        type: "bridgeError",
        message: event.message ?? "Unknown editor error."
    });
});

window.addEventListener("unhandledrejection", (event) => {
    if (event.reason?.name === "Canceled") {
        return;
    }

    const message = event.reason?.message ?? String(event.reason ?? "Unhandled editor promise rejection.");
    postMessage({
        type: "bridgeError",
        message
    });
});

colorScheme.addEventListener("change", () => {
    if (typeof monaco === "undefined") {
        updateDocumentTheme();
        return;
    }

    applyTheme();
});

updateDocumentTheme();

require.config({
    paths: {
        vs: "./vendor/monaco/vs"
    }
});

require(["vs/editor/editor.main"], async () => {
    await Promise.all([filterTemplatesReady, videoSourceLoaderReady]);
    defineThemes();
    createEditor();
});
