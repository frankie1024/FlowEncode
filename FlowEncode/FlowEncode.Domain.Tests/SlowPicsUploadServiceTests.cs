using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using FlowEncode.Application;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class SlowPicsUploadServiceTests
{
    [TestMethod]
    public async Task UploadAsync_Comparison_PerformsXsrfHandshakeHashesAndSkipsCompletedImages()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var imgA0 = WriteFile(tempDir, "a0.png", [1, 2, 3, 4]);
            var imgB0 = WriteFile(tempDir, "b0.png", [5, 6, 7, 8]);
            var imgA1 = WriteFile(tempDir, "a1.png", [9, 10, 11, 12]);
            var imgB1 = WriteFile(tempDir, "b1.png", [13, 14, 15, 16]);

            var uploadedImageUuids = new List<string>();
            Dictionary<string, string>? capturedCreateForm = null;
            string? capturedXsrfHeader = null;

            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler(async (req, ct) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-abc", "/"));
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("BROWSER-ID", "browser-server-1", "/"));
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/comparison")
                    {
                        capturedXsrfHeader = req.Headers.TryGetValues("X-XSRF-TOKEN", out var vals) ? vals.FirstOrDefault() : null;
                        var formRaw = await req.Content!.ReadAsStringAsync(ct);
                        capturedCreateForm = ParseFormUrlEncoded(formRaw);
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("""
                                {
                                  "collectionUuid": "col-uuid-1",
                                  "key": "XyZ987",
                                  "images": [["u-0-0", "u-0-1"], ["u-1-0", "u-1-1"]],
                                  "completeImageUuids": ["u-0-1"]
                                }
                                """, Encoding.UTF8, "application/json")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath.StartsWith("/upload/image/", StringComparison.Ordinal))
                    {
                        var uuid = req.RequestUri.AbsolutePath["/upload/image/".Length..];
                        lock (uploadedImageUuids)
                        {
                            uploadedImageUuids.Add(uuid);
                        }

                        var multipartText = await req.Content!.ReadAsStringAsync(ct);
                        StringAssert.Contains(multipartText, "col-uuid-1");
                        StringAssert.Contains(multipartText, uuid);
                        StringAssert.Contains(multipartText, "browser-server-1");
                        return new HttpResponseMessage(HttpStatusCode.OK);
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask);

            var request = new SlowPicsUploadRequest(
                CollectionName: "Show S01E01 - Source vs Encode",
                Sources:
                [
                    new SlowPicsComparisonSource("Source",
                    [
                        new SlowPicsComparisonImage(imgA0, 5000, "03:28.542", "B", "03:28.542 / 5000"),
                        new SlowPicsComparisonImage(imgA1, 12000, "08:20.500", "P", "08:20.500 / 12000")
                    ]),
                    new SlowPicsComparisonSource("Encode",
                    [
                        new SlowPicsComparisonImage(imgB0, 5000, "03:28.542", "B", "03:28.542 / 5000"),
                        new SlowPicsComparisonImage(imgB1, 12000, "08:20.500", "P", "08:20.500 / 12000")
                    ])
                ],
                IsPublic: true,
                IsNsfw: false,
                RemoveAfterDays: 30,
                TmdbId: "TV_1399",
                Tags: ["anime", "encode"],
                AppendPictureTypeToImageName: true);

            var result = await service.UploadAsync(request);

            Assert.AreEqual("https://slow.pics/c/XyZ987", result.CollectionUrl);
            Assert.AreEqual("XyZ987", result.CollectionKey);
            Assert.AreEqual("browser-server-1", result.BrowserId);
            Assert.AreEqual(3, result.UploadedImages);
            Assert.AreEqual(1, result.SkippedImages);
            Assert.AreEqual("xsrf-abc", capturedXsrfHeader);
            Assert.IsNotNull(capturedCreateForm);
            Assert.AreEqual("Show S01E01 - Source vs Encode", capturedCreateForm["collectionName"]);
            Assert.AreEqual("true", capturedCreateForm["public"]);
            Assert.AreEqual("PUBLIC", capturedCreateForm["visibility"]);
            Assert.AreEqual("false", capturedCreateForm["hentai"]);
            Assert.AreEqual("30", capturedCreateForm["removeAfter"]);
            Assert.AreEqual("TV_1399", capturedCreateForm["tmdbId"]);
            Assert.AreEqual("anime", capturedCreateForm["tags[0]"]);
            Assert.AreEqual("encode", capturedCreateForm["tags[1]"]);
            Assert.AreEqual("Source (B)", capturedCreateForm["comparisons[0].images[0].name"]);
            Assert.AreEqual("Encode (B)", capturedCreateForm["comparisons[0].images[1].name"]);
            Assert.AreEqual("Source (P)", capturedCreateForm["comparisons[1].images[0].name"]);
            Assert.AreEqual(Sha256Hex([1, 2, 3, 4]), capturedCreateForm["comparisons[0].images[0].hashSum"]);
            Assert.AreEqual(Sha256Hex([13, 14, 15, 16]), capturedCreateForm["comparisons[1].images[1].hashSum"]);

            CollectionAssert.AreEquivalent(new[] { "u-0-0", "u-1-0", "u-1-1" }, uploadedImageUuids);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadAsync_DoesNotDuplicatePictureTypeSuffixWhenAlreadyPresent()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var imgA = WriteFile(tempDir, "a.png", [1, 2, 3]);
            var imgB = WriteFile(tempDir, "b.png", [4, 5, 6]);
            Dictionary<string, string>? capturedCreateForm = null;

            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler(async (req, ct) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-dup", "/"));
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/comparison")
                    {
                        capturedCreateForm = ParseFormUrlEncoded(await req.Content!.ReadAsStringAsync(ct));
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("""
                                {
                                  "collectionUuid": "col-dup",
                                  "key": "Dup123",
                                  "images": [["u-0", "u-1"]],
                                  "completeImageUuids": ["u-0", "u-1"]
                                }
                                """, Encoding.UTF8, "application/json")
                        };
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask);

            var request = new SlowPicsUploadRequest(
                CollectionName: "No Duplicate Suffix",
                Sources:
                [
                    new SlowPicsComparisonSource("Source (B)", [new SlowPicsComparisonImage(imgA, 100, "00:04.170", "B", "00:04.170 / 100")]),
                    new SlowPicsComparisonSource("Encode", [new SlowPicsComparisonImage(imgB, 100, "00:04.170", "B", "00:04.170 / 100")])
                ],
                IsPublic: false,
                IsNsfw: false,
                RemoveAfterDays: 0,
                TmdbId: null,
                Tags: null,
                AppendPictureTypeToImageName: true);

            await service.UploadAsync(request);

            Assert.IsNotNull(capturedCreateForm);
            Assert.AreEqual("Source (B)", capturedCreateForm["comparisons[0].images[0].name"]);
            Assert.AreEqual("Encode (B)", capturedCreateForm["comparisons[0].images[1].name"]);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadAsync_HandlesSingleSourceRateLimitAndImageAlreadyComplete()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img0 = WriteFile(tempDir, "only0.png", [21, 22, 23]);
            var img1 = WriteFile(tempDir, "only1.png", [24, 25, 26]);
            var img0Attempts = 0;

            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler((req, _) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-2", "/"));
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/collection")
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("""
                                {
                                  "collectionUuid": "col-single",
                                  "key": "Single1",
                                  "images": [["img-0", "img-1"]],
                                  "completeImageUuids": []
                                }
                                """, Encoding.UTF8, "application/json")
                        });
                    }

                    if (req.RequestUri!.AbsolutePath == "/upload/image/img-0")
                    {
                        img0Attempts++;
                        if (img0Attempts == 1)
                        {
                            var rateLimited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                            rateLimited.Headers.TryAddWithoutValidation("Retry-After", "1");
                            return Task.FromResult(rateLimited);
                        }

                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
                    }

                    if (req.RequestUri!.AbsolutePath == "/upload/image/img-1")
                    {
                        var complete = new HttpResponseMessage(HttpStatusCode.BadRequest);
                        complete.Headers.TryAddWithoutValidation("X-Error-Message", "IMAGE_IS_COMPLETE");
                        return Task.FromResult(complete);
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask);

            var request = new SlowPicsUploadRequest(
                CollectionName: "Single Source",
                Sources:
                [
                    new SlowPicsComparisonSource("Source",
                    [
                        new SlowPicsComparisonImage(img0, 10, "00:00.417", "B"),
                        new SlowPicsComparisonImage(img1, 20, "00:00.833", "B")
                    ])
                ]);

            var result = await service.UploadAsync(request);

            Assert.AreEqual("https://slow.pics/c/Single1", result.CollectionUrl);
            Assert.AreEqual(2, img0Attempts);
            Assert.AreEqual(2, result.UploadedImages);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task GetTagsAsync_ParsesSlowPicsTags()
    {
        var service = new SlowPicsUploadService(
            _ => new FakeHttpMessageHandler((req, _) =>
            {
                Assert.AreEqual("/api/tags", req.RequestUri!.AbsolutePath);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""[{"value":"anime","label":" Anime "},{"value":"hdr","label":"HDR"}]""", Encoding.UTF8, "application/json")
                });
            }));

        var tags = await service.GetTagsAsync();

        Assert.AreEqual(2, tags.Count);
        Assert.AreEqual(new SlowPicsTag("anime", "Anime"), tags[0]);
        Assert.AreEqual(new SlowPicsTag("hdr", "HDR"), tags[1]);
    }

    [TestMethod]
    public async Task UploadAsync_RejectsMoreThan100Frames()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img = WriteFile(tempDir, "frame.png", [1, 2]);
            var frames = Enumerable.Range(0, 101)
                .Select(i => new SlowPicsComparisonImage(img, i, "00:00.000", "B"))
                .ToArray();
            var service = new SlowPicsUploadService(_ => new FakeHttpMessageHandler((_, _) => throw new AssertFailedException("Should not call network")));

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.UploadAsync(new SlowPicsUploadRequest(
                "Too Many",
                [new SlowPicsComparisonSource("Source", frames)])));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public void DpapiSlowPicsAuthStore_EncryptsCredentialsAndCookiesOnDisk()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var tempDir = CreateTempDirectory();
        try
        {
            var authPath = Path.Combine(tempDir, "slowpics-auth.dat");
            var store = new DpapiSlowPicsAuthStore(authPath);
            Assert.IsTrue(store.Load().IsEmpty);

            var expected = new SlowPicsStoredAuth(
                "alice",
                "super-secret-pass-42",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["SESSION"] = "sess-cookie-99" });
            store.Save(expected);

            Assert.IsTrue(File.Exists(authPath));
            var rawText = Encoding.UTF8.GetString(File.ReadAllBytes(authPath));
            Assert.IsFalse(rawText.Contains("super-secret-pass-42", StringComparison.Ordinal));
            Assert.IsFalse(rawText.Contains("sess-cookie-99", StringComparison.Ordinal));

            var loaded = store.Load();
            Assert.AreEqual("alice", loaded.Username);
            Assert.AreEqual("super-secret-pass-42", loaded.Password);
            Assert.AreEqual("sess-cookie-99", loaded.Cookies!["SESSION"]);

            File.WriteAllText(authPath, "corrupted-bytes");
            Assert.IsTrue(store.Load().IsEmpty);

            store.Clear();
            Assert.IsFalse(File.Exists(authPath));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task SignInAndUpload_AutoRenewsExpiredCookiesUsingSavedCredentials()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img = WriteFile(tempDir, "frame.png", [31, 32, 33]);
            var authStore = new DpapiSlowPicsAuthStore(Path.Combine(tempDir, "slowpics-auth.dat"));
            var loginPosts = 0;

            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler(async (req, ct) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-live", "/"));
                        var hasValidSession = cookies.GetCookies(new Uri(SlowPicsUploadService.BaseUrl))["SESSION"]?.Value == "fresh-session";
                        var html = hasValidSession ? "<html><button id=\"logoutBtn\">Logout</button></html>" : "<html>anonymous</html>";
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html) };
                    }

                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/login")
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("<form><input type=\"hidden\" name=\"_csrf\" value=\"csrf-token-77\"/></form>")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/login")
                    {
                        loginPosts++;
                        var form = ParseFormUrlEncoded(await req.Content!.ReadAsStringAsync(ct));
                        Assert.AreEqual("alice", form["username"]);
                        Assert.AreEqual("pass123", form["password"]);
                        Assert.AreEqual("csrf-token-77", form["_csrf"]);
                        Assert.AreEqual("on", form["remember-me"]);
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("SESSION", "fresh-session", "/"));
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("<html><a id=\"logoutBtn\">Logout</a></html>")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/collection")
                    {
                        Assert.AreEqual("fresh-session", cookies.GetCookies(new Uri(SlowPicsUploadService.BaseUrl))["SESSION"]?.Value);
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("""
                                {
                                  "collectionUuid": "col-auth",
                                  "key": "AuthKey1",
                                  "images": [["img-auth-0"]],
                                  "completeImageUuids": []
                                }
                                """, Encoding.UTF8, "application/json")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/image/img-auth-0")
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK);
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask,
                authStore: authStore);

            // 1. Sign in and verify persisted account status
            var status = await service.SignInAsync("alice", "pass123", rememberCredentials: true);
            Assert.IsTrue(status.IsSignedIn);
            Assert.AreEqual("alice", status.Username);
            Assert.IsTrue(status.HasSavedCredentials);
            Assert.AreEqual(1, loginPosts);
            Assert.IsTrue(service.GetAccountStatus().IsSignedIn);

            // 2. Simulate expired cookie on disk: UploadAsync should auto re-login using DPAPI-saved credentials
            authStore.Save(new SlowPicsStoredAuth(
                "alice",
                "pass123",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["SESSION"] = "stale-session" }));

            var uploadResult = await service.UploadAsync(new SlowPicsUploadRequest(
                "Auth Comp",
                [new SlowPicsComparisonSource("Source", [new SlowPicsComparisonImage(img, 5, "00:00.208", "B")])]));

            Assert.AreEqual(2, loginPosts);
            Assert.IsTrue(uploadResult.UploadedAsSignedInUser);
            Assert.AreEqual("alice", uploadResult.SignedInUsername);
            Assert.AreEqual("fresh-session", authStore.Load().Cookies!["SESSION"]);

            // 3. Sign out clears saved credentials and cookies
            await service.SignOutAsync();
            Assert.IsFalse(service.GetAccountStatus().IsSignedIn);
            Assert.IsTrue(authStore.Load().IsEmpty);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task SignInAsync_WhenRejected_ThrowsAndDoesNotPersistCredentials()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var authStore = new DpapiSlowPicsAuthStore(Path.Combine(tempDir, "slowpics-auth.dat"));
            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler((req, _) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-bad", "/"));
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") });
                    }

                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/login")
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("<input type=\"hidden\" value=\"tok-9\" name=\"_csrf\">")
                        });
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/login")
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            RequestMessage = req,
                            Content = new StringContent("<html><div>Invalid credentials</div></html>")
                        });
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask,
                authStore: authStore);

            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.SignInAsync("alice", "wrong-pass"));
            Assert.IsFalse(service.GetAccountStatus().IsSignedIn);
            Assert.IsTrue(authStore.Load().IsEmpty);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadAsync_WhenSavedCredentialsFailRenewal_ThrowsSessionExpiredAndClearsAuth()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img = WriteFile(tempDir, "frame.png", [41, 42, 43]);
            var authStore = new DpapiSlowPicsAuthStore(Path.Combine(tempDir, "slowpics-auth.dat"));
            authStore.Save(new SlowPicsStoredAuth(
                "alice",
                "old-pass",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["SESSION"] = "expired-session" }));

            var uploadEndpointCalled = false;
            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler((req, _) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-exp", "/"));
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>anonymous</html>") });
                    }

                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/login")
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("<input type=\"hidden\" name=\"_csrf\" value=\"tok-exp\">")
                        });
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/login")
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            RequestMessage = req,
                            Content = new StringContent("<html><div>Invalid credentials</div></html>")
                        });
                    }

                    uploadEndpointCalled = true;
                    throw new AssertFailedException($"Should not attempt anonymous upload after renewal failure: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask,
                authStore: authStore);

            var ex = await Assert.ThrowsExactlyAsync<SlowPicsSessionExpiredException>(() => service.UploadAsync(new SlowPicsUploadRequest(
                "Auth Fail",
                [new SlowPicsComparisonSource("Source", [new SlowPicsComparisonImage(img, 5, "00:00.208", "B")])])));

            Assert.IsTrue(ex.HadSavedCredentials);
            Assert.AreEqual("alice", ex.Username);
            Assert.IsFalse(uploadEndpointCalled);
            Assert.IsFalse(service.GetAccountStatus().IsSignedIn);
            Assert.IsTrue(authStore.Load().IsEmpty);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadAsync_WhenSessionOnlyCookiesExpire_ThrowsSessionExpiredAndClearsAuth()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img = WriteFile(tempDir, "frame.png", [51, 52, 53]);
            var authStore = new DpapiSlowPicsAuthStore(Path.Combine(tempDir, "slowpics-auth.dat"));
            authStore.Save(new SlowPicsStoredAuth(
                "alice",
                null,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["SESSION"] = "expired-session" }));

            var service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler((req, _) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-exp2", "/"));
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>anonymous</html>") });
                    }

                    throw new AssertFailedException($"Should not proceed anonymously: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask,
                authStore: authStore);

            var ex = await Assert.ThrowsExactlyAsync<SlowPicsSessionExpiredException>(() => service.UploadAsync(new SlowPicsUploadRequest(
                "Session Expired",
                [new SlowPicsComparisonSource("Source", [new SlowPicsComparisonImage(img, 5, "00:00.208", "B")])])));

            Assert.IsFalse(ex.HadSavedCredentials);
            Assert.IsFalse(service.GetAccountStatus().IsSignedIn);
            Assert.IsTrue(authStore.Load().IsEmpty);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task UploadAsync_WhenSignedOutMidUpload_DoesNotResurrectStoredAuth()
    {
        var tempDir = CreateTempDirectory();
        try
        {
            var img = WriteFile(tempDir, "frame.png", [61, 62, 63]);
            var authStore = new DpapiSlowPicsAuthStore(Path.Combine(tempDir, "slowpics-auth.dat"));
            authStore.Save(new SlowPicsStoredAuth(
                "alice",
                "secret-pass",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["SESSION"] = "live-session" }));

            SlowPicsUploadService? service = null;
            service = new SlowPicsUploadService(
                cookies => new FakeHttpMessageHandler(async (req, _) =>
                {
                    if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath == "/comparison")
                    {
                        cookies.Add(new Uri(SlowPicsUploadService.BaseUrl), new Cookie("XSRF-TOKEN", "xsrf-race", "/"));
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("<html><button id=\"logoutBtn\">Logout</button></html>")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/collection")
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent("""
                                {
                                  "collectionUuid": "col-race",
                                  "key": "Race1",
                                  "images": [["img-race-0"]],
                                  "completeImageUuids": []
                                }
                                """, Encoding.UTF8, "application/json")
                        };
                    }

                    if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath == "/upload/image/img-race-0")
                    {
                        await service!.SignOutAsync();
                        return new HttpResponseMessage(HttpStatusCode.OK);
                    }

                    throw new AssertFailedException($"Unexpected request: {req.Method} {req.RequestUri}");
                }),
                delayAsync: static (_, _) => Task.CompletedTask,
                authStore: authStore);

            await service.UploadAsync(new SlowPicsUploadRequest(
                "Race Test",
                [new SlowPicsComparisonSource("Source", [new SlowPicsComparisonImage(img, 5, "00:00.208", "B")])]));

            Assert.IsFalse(service.GetAccountStatus().IsSignedIn);
            Assert.IsTrue(authStore.Load().IsEmpty);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "FlowEncodeTests", $"slowpics-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static string WriteFile(string dir, string name, byte[] bytes)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static Dictionary<string, string> ParseFormUrlEncoded(string raw)
    {
        var parsed = HttpUtility.ParseQueryString(raw);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string? key in parsed.AllKeys)
        {
            if (key is not null)
            {
                result[key] = parsed[key] ?? string.Empty;
            }
        }

        return result;
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
