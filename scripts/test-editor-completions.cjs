const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const code = fs.readFileSync(require.resolve("../FlowEncode/Assets/VapourSynthEditor/editor.js"), "utf8");
let requests = 0;
const local = () => ["local"];
const context = vm.createContext({
    languageFeatures: { isRuntimeReady: true },
    languageFeatureIndex: {
        namespaceMap: new Map([["std", {}]]),
        functionMap: new Map([["core.std.Trim", { qualifiedName: "core.std.Trim", parameters: [{ name: "clip" }, { name: "first" }] }]])
    },
    NON_CLIP_VARIABLES: new Set(["vs", "core"]),
    PYTHON_KEYWORDS: [],
    getWordRange() {},
    isLikelyPipelineVarAssignment: () => false,
    createParameterSuggestions: local,
    createRootMemberSuggestions: local,
    createVsConstantSuggestions: local,
    createClipMemberSuggestions: local,
    createNamespaceFunctionSuggestions: local,
    buildLanguageRequestPayload() {},
    normalizeText: String,
    requestLanguageFeature() { requests++; return []; },
    mapLspCompletionItems: () => [],
    mergeCompletionSuggestions: x => x
});
for (const name of [
    "collectModelClipVariables",
    "getChainTokenBeforeCursor",
    "parseVapourSynthChain",
    "resolveVapourSynthFunctionFromChain",
    "findEnclosingCallContext",
    "isAuthoritativeVsChain",
    "provideVapourSynthCompletions",
    "providePythonCompletions"
]) {
    const start = code.indexOf("function " + name + "(");
    assert.ok(start > 0, `Missing function ${name}`);
    vm.runInContext((name === "providePythonCompletions" ? "async " : "") +
        code.slice(start, code.indexOf("\n}", start) + 2), context);
}
async function check(source, jedi) {
    const lines = source.split("\n");
    const model = { getLineContent: n => lines[n - 1], getLineCount: () => lines.length };
    requests = 0;
    await context.providePythonCompletions(model, { lineNumber: lines.length, column: lines.at(-1).length + 1 });
    assert.equal(requests, Number(jedi), `Expected jedi=${jedi} for:\n${source}`);
}
(async () => {
    // Authoritative VS chains should bypass Jedi
    for (const s of [
        "core.",
        "core.std.",
        "vs.",
        "vs.core.",
        "vs.core.std.Tr",
        "import vapoursynth as vs\ncore = vs.core\ncore.std.",
        "from vapoursynth import core\ncore.std.",
        "def denoise(clip: vs.VideoNode) -> vs.VideoNode:\n    return clip\ncore.std.",
        "for p in core.plugins():\n    pass\ncore.std.",
        "msg = \"a; core = {}\"\ncore.std."
    ]) {
        await check(s, false);
    }

    // Non-authoritative, call arguments, shadowed names, and unknown chains must keep Jedi
    for (const s of [
        "core.std.Trim(s",
        "core.std.Trim(core.",
        "core.std.Trim(\n    core.",
        "my_list.",
        "imp",
        "core = {}\ncore.",
        "vs = {}\nvs.",
        "core = {}; core.",
        "from other import foo, core\ncore.",
        "from other import (\n    foo,\n    core\n)\ncore.",
        "x = core = {}\ncore.",
        "(a, core) = (1, {})\ncore.",
        "a, *core = items\ncore.",
        "def f(core):\n    core.",
        "def f(\n    core,\n):\n    core.",
        "for a, core in items:\n    core.",
        "with ctx() as core:\n    core.",
        "f = lambda core: core.",
        "if (core := {}):\n    core.",
        "clip = obj\nclip.",
        "core.unknown.",
        "core.std.Trim."
    ]) {
        await check(s, true);
    }

    context.languageFeatures.isRuntimeReady = false;
    await check("core.", true);
    context.languageFeatures.isRuntimeReady = true;
    context.createRootMemberSuggestions = () => [];
    await check("core.", true);
})();
