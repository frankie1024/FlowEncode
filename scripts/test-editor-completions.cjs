const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const code = fs.readFileSync(require.resolve("../FlowEncode/Assets/VapourSynthEditor/editor.js"), "utf8");
let requests = 0;
const local = () => ["local"];
const context = vm.createContext({
    languageFeatures: { isRuntimeReady: true },
    languageFeatureIndex: { namespaceMap: new Map([["std", {}]]) },
    NON_CLIP_VARIABLES: new Set(["vs", "core"]), PYTHON_KEYWORDS: [],
    getWordRange() {}, isLikelyPipelineVarAssignment: () => false,
    findEnclosingCallContext: () => null, createParameterSuggestions: local,
    createRootMemberSuggestions: local, createVsConstantSuggestions: local,
    createClipMemberSuggestions: local, createNamespaceFunctionSuggestions: local,
    buildLanguageRequestPayload() {}, normalizeText: String,
    requestLanguageFeature() { requests++; return []; },
    mapLspCompletionItems: () => [], mergeCompletionSuggestions: x => x
});
for (const name of ["collectModelClipVariables", "getChainTokenBeforeCursor", "parseVapourSynthChain",
                    "isAuthoritativeVsChain", "provideVapourSynthCompletions", "providePythonCompletions"]) {
    const start = code.indexOf("function " + name + "(");
    assert.ok(start > 0);
    vm.runInContext((name === "providePythonCompletions" ? "async " : "") +
        code.slice(start, code.indexOf("\n}", start) + 2), context);
}
async function check(source, jedi) {
    const lines = source.split("\n");
    const model = { getLineContent: n => lines[n-1], getLineCount: () => lines.length };
    requests = 0;
    await context.providePythonCompletions(model, {lineNumber: lines.length, column: lines.at(-1).length + 1});
    assert.equal(requests, Number(jedi), source);
}
(async () => {
    for (const s of ["core.", "core.std.", "vs.", "vs.core.", "vs.core.std.Tr",
                     "import vapoursynth as vs\ncore = vs.core\ncore.std."]) await check(s, false);
    for (const s of ["core.std.Trim(s", "core.std.Trim(core.", "my_list.", "imp", "core = {}\ncore.",
                     "vs = {}\nvs.", "core = {}; core.", "clip = obj\nclip.", "core.unknown.",
                     "def f(core):\n    core.", "core.std.Trim."]) await check(s, true);
    context.languageFeatures.isRuntimeReady = false;
    await check("core.", true);
    context.languageFeatures.isRuntimeReady = true;
    context.createRootMemberSuggestions = () => [];
    await check("core.", true);
})();
