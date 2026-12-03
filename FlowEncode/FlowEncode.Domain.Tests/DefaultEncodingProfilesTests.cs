using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class DefaultEncodingProfilesTests
{
    [TestMethod]
    public void GetDefault_WhenX264Requested_ReturnsCleanPresetDrivenDefaults()
    {
        var profile = DefaultEncodingProfiles.GetDefault(EncoderKind.X264);

        Assert.AreEqual("veryslow", profile.Preset);
        Assert.AreEqual(string.Empty, profile.Tune);
        Assert.AreEqual("High", profile.Profile);
        Assert.AreEqual(RateControlMode.Crf, profile.RateControl);
        Assert.AreEqual(18d, profile.Quality);
        Assert.AreEqual("264", profile.OutputContainer);
        Assert.AreEqual("--level 4.1 --vbv-bufsize 78125 --vbv-maxrate 62500 --ref 4 --keyint 240 --deblock -1:-1 --psy-rd 1.00:0.00 --qcomp 0.65 --aq-mode 3 --aq-strength 0.8 --no-mbtree --ipratio 1.30 --pbratio 1.20 --no-fast-pskip --no-dct-decimate", profile.AdditionalArguments);
        Assert.AreEqual(string.Empty, profile.UhdParameters);
    }

    [TestMethod]
    public void GetDefault_WhenX265Requested_ReturnsCleanPresetDrivenDefaults()
    {
        var profile = DefaultEncodingProfiles.GetDefault(EncoderKind.X265);

        Assert.AreEqual("slower", profile.Preset);
        Assert.AreEqual(string.Empty, profile.Tune);
        Assert.AreEqual("main10", profile.Profile);
        Assert.AreEqual(RateControlMode.Crf, profile.RateControl);
        Assert.AreEqual(18d, profile.Quality);
        Assert.AreEqual("hevc", profile.OutputContainer);
        Assert.AreEqual("--level-idc 5.1 --high-tier --vbv-bufsize 160000 --vbv-maxrate 160000 --hrd --aud --repeat-headers --no-open-gop --keyint 240 --no-sao --no-strong-intra-smoothing --deblock -1:-1 --psy-rd 1.5 --psy-rdoq 1.0 --rskip 2 --rskip-edge-threshold 2 --qcomp 0.65 --aq-mode 3 --aq-strength 0.75 --cbqpoffs -2 --crqpoffs -2 --no-cutree --ipratio 1.3 --pbratio 1.2", profile.AdditionalArguments);
        Assert.AreEqual(string.Empty, profile.UhdParameters);
    }

    [TestMethod]
    public void GetDefault_WhenSvtAv1Requested_ReturnsOfficialTuneAndNoExtraArguments()
    {
        var profile = DefaultEncodingProfiles.GetDefault(EncoderKind.SvtAv1);

        Assert.AreEqual("3", profile.Preset);
        Assert.AreEqual("VQ", profile.Tune);
        Assert.AreEqual("main", profile.Profile);
        Assert.AreEqual(RateControlMode.Crf, profile.RateControl);
        Assert.AreEqual(17d, profile.Quality);
        Assert.AreEqual("ivf", profile.OutputContainer);
        Assert.AreEqual("--keyint 10s --lookahead 60 --hierarchical-levels 4 --enable-tf 0 --enable-qm 1 --qm-min 8 --enable-variance-boost 1 --variance-boost-strength 2 --sharpness 0 --ac-bias 1.5 --enable-stat-report 1", profile.AdditionalArguments);
        Assert.AreEqual(string.Empty, profile.UhdParameters);
    }

    [TestMethod]
    [DataRow(EncoderKind.X264)]
    [DataRow(EncoderKind.X265)]
    [DataRow(EncoderKind.SvtAv1)]
    public void GetDefault_AllEncoders_PassValidationWithoutConflictsOrForbiddenParallelOptions(EncoderKind kind)
    {
        var profile = DefaultEncodingProfiles.GetDefault(kind);

        RequestValidation.ValidateEncodingProfile(profile);
        Assert.IsNull(EncoderArgumentConflictValidator.FindFirstConflict(kind, profile.AdditionalArguments, profile.UhdParameters));
        Assert.IsNull(ParallelVideoAv1anArgumentBuilder.FindForbiddenUserArgument(profile.AdditionalArguments));
        Assert.IsFalse(SvtAv1ProfileConstraints.HasTwoPassOverlayConflict(profile with { RateControl = RateControlMode.TwoPass }));
    }

    [TestMethod]
    public void NormalizeTuneForCli_WithSvtAv1Aliases_ReturnsOfficialNumericValue()
    {
        var cases = new (string Input, string Expected)[]
        {
            ("VQ", "0"),
            ("IQ", "3"),
            ("MS-SSIM", "4"),
            ("Still Picture", "4")
        };

        foreach (var (input, expected) in cases)
        {
            var normalized = EncoderArgumentValueNormalizer.NormalizeTuneForCli(EncoderKind.SvtAv1, input);
            Assert.AreEqual(expected, normalized, $"Input: {input}");
        }
    }

    [TestMethod]
    public void NormalizeTuneForUi_WithSvtAv1NumericValues_ReturnsOfficialDisplayLabel()
    {
        var cases = new (string Input, string Expected)[]
        {
            ("0", "VQ"),
            ("3", "IQ"),
            ("4", "MS-SSIM")
        };

        foreach (var (input, expected) in cases)
        {
            var normalized = EncoderArgumentValueNormalizer.NormalizeTuneForUi(EncoderKind.SvtAv1, input);
            Assert.AreEqual(expected, normalized, $"Input: {input}");
        }
    }
}
