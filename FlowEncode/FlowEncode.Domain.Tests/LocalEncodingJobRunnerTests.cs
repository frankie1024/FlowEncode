using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class LocalEncodingJobRunnerTests
{
    [TestMethod]
    public void TokenizeCommandLine_PreservesQuotedPathAndCompositeValues()
    {
        var commandLine = "--crf 16 --dhdr10-info \"D:\\hdr meta\\hdr10plus.json\" --master-display \"G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)\" --max-cll 1000,400";

        var tokens = EncodingCommandBuilder.TokenizeCommandLine(commandLine);

        CollectionAssert.AreEqual(
            new[]
            {
                "--crf",
                "16",
                "--dhdr10-info",
                "D:\\hdr meta\\hdr10plus.json",
                "--master-display",
                "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)",
                "--max-cll",
                "1000,400"
            },
            tokens.ToArray());
    }

    [TestMethod]
    public void TokenizeCommandLine_PreservesLegacySingleQuotedValues()
    {
        var commandLine = "--dhdr10-info 'D:\\hdr meta\\hdr10plus.json' --zones '0,100,b=0.8'";

        var tokens = EncodingCommandBuilder.TokenizeCommandLine(commandLine);

        CollectionAssert.AreEqual(
            new[]
            {
                "--dhdr10-info",
                "D:\\hdr meta\\hdr10plus.json",
                "--zones",
                "0,100,b=0.8"
            },
            tokens.ToArray());
    }

    [TestMethod]
    public void CreateProcess_UsesArgumentListWithoutShellQuotingArtifacts()
    {
        var command = new ProcessCommand(
            "x265.exe",
            [
                "--input",
                "-",
                "--stats",
                "D:\\temp path\\x265 pass.log",
                "--dhdr10-info",
                "D:\\hdr meta\\hdr10plus.json"
            ],
            "\"x265.exe\" --input -");

        using var process = LocalEncodingJobRunner.CreateProcess(command, "D:\\encoders\\x265.exe", redirectStandardInput: true);

        Assert.AreEqual("x265.exe", process.StartInfo.FileName);
        Assert.IsFalse(process.StartInfo.UseShellExecute);
        Assert.IsTrue(process.StartInfo.RedirectStandardInput);
        CollectionAssert.AreEqual(command.Arguments.ToArray(), process.StartInfo.ArgumentList.ToArray());
    }

    [TestMethod]
    public void FrozenVapourSynthInput_PreservesScriptBytesAndCleansUpItsRunner()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "FlowEncodeSnapshotTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var scriptPath = Path.Combine(tempRoot, "mutiny.vpy");
            const string scriptBody = "import awsmfunc as awf\nsample = awf.SelectRangeEvery(src, every=2400, length=80, offset=[3000, 3000])\nsample.set_output()\n";
            File.WriteAllText(scriptPath, scriptBody, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var originalBytes = File.ReadAllBytes(scriptPath);
            string frozenPath;
            using (var input = VapourSynthEncodingInput.Capture(scriptPath, InputPipelineKind.VapourSynth, Assert.Fail))
            {
                Assert.IsNotNull(input);
                frozenPath = input.ScriptPath;
                Assert.AreNotEqual(scriptPath, frozenPath);
                CollectionAssert.AreEqual(originalBytes, Convert.FromBase64String(input.Snapshot.Base64Content));
                StringAssert.Contains(File.ReadAllText(frozenPath), input.Snapshot.Base64Content);

                File.WriteAllText(scriptPath, "src.set_output()\n", System.Text.Encoding.UTF8);
                CollectionAssert.AreEqual(originalBytes, Convert.FromBase64String(input.Snapshot.Base64Content));
            }

            Assert.IsFalse(File.Exists(frozenPath));
            Assert.IsNull(VapourSynthEncodingInput.Capture(scriptPath, InputPipelineKind.FfmpegPipe, Assert.Fail));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }
}
