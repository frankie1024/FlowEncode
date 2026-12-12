"""Compare the isolated line protocol with the one-shot CLI on the installed runtime."""
import json
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[1] / "FlowEncode/Assets/VapourSynthEditor/python"
helper = root / "diagnose_script.py"
index = json.loads(subprocess.check_output([sys.executable, root / "introspect_runtime.py"]))["diagnosticsIndex"]
cases = [
    "a =", "x = (", "print('🍎') ; x = ", "", "core.xxx.Bad()", "core.std.Trmi()",
    "core.std.Trim(src, frist=2)", "core.std.Trim(src, first=2)", "core.std.Crop(src, left=1)",
    "clip.set_output()", "src.set_output(0)\nsrc.set_output(0)", "foo.set_output(1)",
    "src=core.std.BlankClip()\nsrc.std.Trim(first=1).set_output()", "vs.core.abc.xyz()",
    "a = core.std.BlankClip()\nb = core.std.Trim(a)\na = core.std.FlipVertical(a)\nb.set_output()",
    "core.std.BlankClip().set_output(1)", "x='中文😀'; core.std.Trimm()", "core.std.Trim(src, **opts)",
    "a=core.std.BlankClip()\na.wdith", "vs.core.std.Trim(a, last=5)", "core.std.CropRel(src, top=3)",
    "a=core.std.BlankClip()\na.set_output()\na.set_output()", "print('hi')",
]
with subprocess.Popen([sys.executable, "-I", "-S", "-u", helper, "--worker"],
                      stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8") as proc:
    def send(**request):
        proc.stdin.write(json.dumps(request) + "\n")
        proc.stdin.flush()
        return json.loads(proc.stdout.readline())

    assert send(type="diagnose", source="if")["diagnostics"][0]["code"] == "python-syntax"
    assert send(type="setIndex", indexVersion=1, index=index)["indexVersion"] == 1
    for n, script in enumerate(cases):
        source = "import vapoursynth as vs\ncore = vs.core\n" + script
        expected = json.loads(subprocess.check_output([sys.executable, helper],
                              input=json.dumps({"content": source}).encode()))
        actual = send(type="diagnose", requestId=n, source=source)
        assert actual.pop("requestId") == n and actual == expected, (script, actual, expected)
    index["functionParams"]["std.Trim"]["hasVarKwargs"] = True
    send(type="setIndex", indexVersion=2, index=index)
    assert not any("frist" in x["message"] for x in send(type="diagnose", source=(
        "import vapoursynth as vs\ncore=vs.core\ncore.std.Trim(src, frist=2)"))["diagnostics"])
print(f"{len(cases)} diagnostics match")
