// Test harness: a software passkey authenticator.
//   register <api> <secret> <public> <users> <keysOut>  — registers real passkeys via the passwordless API
//   verify   <exportFile> <keysFile>                    — proves exported data lets a *new* WebAuthn server
//                                                         (fresh fido2-net-lib instance) verify the original passkeys
using System.Formats.Cbor;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fido2NetLib;
using Fido2NetLib.Objects;

const string RpId = "example.com";
const string Origin = "https://example.com";

static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
static byte[] FromB64Url(string s)
{
    s = s.Replace('-', '+').Replace('_', '/');
    return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
}
static byte[] BE32(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

static byte[] CoseKey(ECDsa key)
{
    var p = key.ExportParameters(false);
    var w = new CborWriter(CborConformanceMode.Ctap2Canonical);
    w.WriteStartMap(5);
    w.WriteInt32(1); w.WriteInt32(2);      // kty: EC2
    w.WriteInt32(3); w.WriteInt32(-7);     // alg: ES256
    w.WriteInt32(-1); w.WriteInt32(1);     // crv: P-256
    w.WriteInt32(-2); w.WriteByteString(p.Q.X);
    w.WriteInt32(-3); w.WriteByteString(p.Q.Y);
    w.WriteEndMap();
    return w.Encode();
}

static (string authData, string clientData, string sig) Assert(ECDsa key, string challenge, uint counter)
{
    var authData = SHA256.HashData(Encoding.UTF8.GetBytes(RpId)).Concat(new byte[] { 0x05 }).Concat(BE32(counter)).ToArray(); // UP|UV
    var clientData = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "webauthn.get", challenge, origin = Origin, crossOrigin = false }));
    var sig = key.SignData(authData.Concat(SHA256.HashData(clientData)).ToArray(), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    return (B64Url(authData), B64Url(clientData), B64Url(sig));
}

static object AssertionResponse(byte[] credId, string userId, (string authData, string clientData, string sig) a) => new
{
    id = B64Url(credId),
    rawId = B64Url(credId),
    type = "public-key",
    response = new { authenticatorData = a.authData, clientDataJSON = a.clientData, signature = a.sig, userHandle = B64Url(Encoding.UTF8.GetBytes(userId)) },
    clientExtensionResults = new { },
};

async Task<JsonNode> Post(HttpClient http, string path, object body, string header, string key)
{
    using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
    req.Headers.Add(header, key);
    using var res = await http.SendAsync(req);
    var text = await res.Content.ReadAsStringAsync();
    if (!res.IsSuccessStatusCode) throw new Exception($"POST {path} -> {(int)res.StatusCode}: {text}");
    return string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text);
}

if (args[0] == "register")
{
    var (api, secret, pub, users, keysOut) = (args[1], args[2], args[3], int.Parse(args[4]), args[5]);
    var http = new HttpClient { BaseAddress = new Uri(api) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
    var keys = new JsonArray();
    var sem = new SemaphoreSlim(8);
    var tasks = new List<Task>();
    for (var i = 0; i < users; i++)
    {
        var idx = i;
        tasks.Add(Task.Run(async () =>
        {
            await sem.WaitAsync();
            try
            {
                var userId = $"user-{idx:D4}";
                var passkeys = idx < 10 ? 2 : 1;
                for (var k = 0; k < passkeys; k++)
                {
                    var plaintext = idx % 2 == 1;
                    var tok = await Post(http, "register/token", new
                    {
                        userId, username = $"{userId}@example.com", displayName = $"User {idx}",
                        aliases = k == 0 ? new[] { $"{userId}@example.com" } : null, aliasHashing = !plaintext,
                    }, "ApiSecret", secret);
                    var begin = await Post(http, "register/begin", new { token = tok["token"]!.GetValue<string>(), origin = Origin, RPID = RpId }, "ApiKey", pub);
                    var challenge = begin["data"]!["challenge"]!.GetValue<string>();

                    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                    var credId = RandomNumberGenerator.GetBytes(32);
                    byte flags = (byte)(idx % 3 == 0 ? 0x5D : 0x45); // some backed-up (BE|BS) passkeys
                    var authData = SHA256.HashData(Encoding.UTF8.GetBytes(RpId))
                        .Concat(new[] { flags }).Concat(BE32(0)).Concat(new byte[16])
                        .Concat(new[] { (byte)0, (byte)credId.Length }).Concat(credId).Concat(CoseKey(key)).ToArray();
                    var w = new CborWriter(CborConformanceMode.Ctap2Canonical);
                    w.WriteStartMap(3);
                    w.WriteTextString("fmt"); w.WriteTextString("none");
                    w.WriteTextString("attStmt"); w.WriteStartMap(0); w.WriteEndMap();
                    w.WriteTextString("authData"); w.WriteByteString(authData);
                    w.WriteEndMap();
                    var clientData = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "webauthn.create", challenge, origin = Origin, crossOrigin = false }));

                    await Post(http, "register/complete", new
                    {
                        session = begin["session"]!.GetValue<string>(), origin = Origin, RPID = RpId, nickname = $"Key {k} of {userId}",
                        response = new
                        {
                            id = B64Url(credId), rawId = B64Url(credId), type = "public-key",
                            response = new { clientDataJSON = B64Url(clientData), attestationObject = B64Url(w.Encode()), transports = new[] { "internal", "hybrid" } },
                            clientExtensionResults = new { },
                        },
                    }, "ApiKey", pub);

                    uint counter = 0;
                    // Sign in to the real server with the first 5 users, so lastUsedAt and the counter move.
                    if (idx < 5)
                    {
                        var sb = await Post(http, "signin/begin", new { userId, origin = Origin, RPID = RpId }, "ApiKey", pub);
                        counter = 7;
                        var a = Assert(key, sb["data"]!["challenge"]!.GetValue<string>(), counter);
                        var sc = await Post(http, "signin/complete", new { session = sb["session"]!.GetValue<string>(), origin = Origin, RPID = RpId, response = AssertionResponse(credId, userId, a) }, "ApiKey", pub);
                        var v = await Post(http, "signin/verify", new { token = sc["token"]!.GetValue<string>() }, "ApiSecret", secret);
                        if (v["success"]?.GetValue<bool>() != true || v["userId"]?.GetValue<string>() != userId) throw new Exception("server sign-in verify failed: " + v);
                    }

                    lock (keys)
                        keys.Add(new JsonObject
                        {
                            ["userId"] = userId, ["credentialId"] = B64Url(credId), ["counter"] = counter,
                            ["privateKey"] = Convert.ToBase64String(key.ExportPkcs8PrivateKey()),
                            ["alias"] = k == 0 ? $"{userId}@example.com" : null, ["aliasPlaintext"] = k == 0 && plaintext,
                        });
                }
            }
            finally { sem.Release(); }
        }));
    }
    await Task.WhenAll(tasks);
    // A user who has an alias but never registered a passkey.
    await Post(http, "alias", new { userId = "alias-only-user", aliases = new[] { "aliasonly@example.com" }, hashing = false }, "ApiSecret", secret);
    File.WriteAllText(keysOut, keys.ToJsonString());
    Console.WriteLine($"Registered {keys.Count} passkeys for {users} users (+1 alias-only user).");
    return 0;
}

if (args[0] == "verify")
{
    var export = JsonNode.Parse(File.ReadAllText(args[1]))!;
    var keys = JsonNode.Parse(File.ReadAllText(args[2]))!.AsArray();
    var byCred = new Dictionary<string, (JsonNode cred, JsonNode user)>();
    foreach (var u in export["users"]!.AsArray())
        foreach (var c in u!["credentials"]!.AsArray())
            byCred[c!["descriptor"]!["id"]!.GetValue<string>()] = (c, u);

    // A brand-new WebAuthn server that has never seen these users.
    var fido2 = new Fido2(new Fido2Configuration { ServerDomain = RpId, ServerName = "New provider", Origins = new HashSet<string> { Origin } });

    int ok = 0, missing = 0, failed = 0, aliasOk = 0, aliasBad = 0;
    foreach (var k in keys)
    {
        var credIdStr = k!["credentialId"]!.GetValue<string>();
        if (!byCred.TryGetValue(credIdStr, out var found)) { missing++; continue; }
        var (cred, user) = found;
        var userId = k["userId"]!.GetValue<string>();

        if (k["alias"] is { } alias)
        {
            var exported = user["aliases"]!.AsArray().Select(a => a!["plaintext"]?.GetValue<string>()).ToList();
            var expectPlain = k["aliasPlaintext"]!.GetValue<bool>();
            if (expectPlain ? exported.Contains(alias.GetValue<string>()) : exported.All(p => p is null)) aliasOk++; else aliasBad++;
        }

        try
        {
            if (user["userId"]!.GetValue<string>() != userId) throw new Exception("credential exported under wrong user");
            var credId = FromB64Url(credIdStr);
            var challenge = RandomNumberGenerator.GetBytes(32);
            var options = AssertionOptions.FromJson(JsonSerializer.Serialize(new
            {
                challenge = B64Url(challenge), timeout = 60000, rpId = RpId, userVerification = "preferred",
                allowCredentials = new[] { new { type = "public-key", id = credIdStr } },
            }));

            using var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(k["privateKey"]!.GetValue<string>()), out _);
            var storedCounter = cred["signatureCounter"]!.GetValue<uint>();
            var a = Assert(key, B64Url(challenge), storedCounter + 1);
            var response = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(JsonSerializer.Serialize(AssertionResponse(credId, userId, a)));

            var storedUserHandle = Convert.FromBase64String(cred["userHandle"]!.GetValue<string>());
            var result = await fido2.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = response,
                OriginalOptions = options,
                StoredPublicKey = Convert.FromBase64String(cred["publicKey"]!.GetValue<string>()),
                StoredSignatureCounter = storedCounter,
                IsUserHandleOwnerOfCredentialIdCallback = (p, _) => Task.FromResult(p.UserHandle.SequenceEqual(storedUserHandle)),
            });
            if (result.SignCount != storedCounter + 1) throw new Exception("unexpected sign count");
            ok++;
        }
        catch (Exception e)
        {
            failed++;
            if (failed <= 5) Console.WriteLine($"FAIL {userId} {credIdStr}: {e.Message}");
        }
    }

    // Negative control: a signature from the wrong key must be rejected.
    var negRejected = false;
    {
        var k0 = keys[0]!; var k1 = keys[^1]!;
        var (cred, _) = byCred[k0["credentialId"]!.GetValue<string>()];
        var challenge = RandomNumberGenerator.GetBytes(32);
        var options = AssertionOptions.FromJson(JsonSerializer.Serialize(new { challenge = B64Url(challenge), rpId = RpId, userVerification = "preferred", allowCredentials = new object[0] }));
        using var wrong = ECDsa.Create();
        wrong.ImportPkcs8PrivateKey(Convert.FromBase64String(k1["privateKey"]!.GetValue<string>()), out _);
        var a = Assert(wrong, B64Url(challenge), 1000);
        var resp = JsonSerializer.Deserialize<AuthenticatorAssertionRawResponse>(JsonSerializer.Serialize(AssertionResponse(FromB64Url(k0["credentialId"]!.GetValue<string>()), k0["userId"]!.GetValue<string>(), a)));
        try
        {
            await fido2.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = resp, OriginalOptions = options,
                StoredPublicKey = Convert.FromBase64String(cred["publicKey"]!.GetValue<string>()), StoredSignatureCounter = 0,
                IsUserHandleOwnerOfCredentialIdCallback = (_, _) => Task.FromResult(true),
            });
        }
        catch (Fido2VerificationException) { negRejected = true; }
    }

    Console.WriteLine($"Passkeys verified by a new WebAuthn server using only exported data: {ok}/{keys.Count}");
    Console.WriteLine($"Missing from export: {missing}   Failed verification: {failed}");
    Console.WriteLine($"Alias checks passed: {aliasOk}   failed: {aliasBad}");
    Console.WriteLine($"Wrong-key signature rejected (negative control): {negRejected}");
    return ok == keys.Count && missing == 0 && failed == 0 && aliasBad == 0 && negRejected ? 0 : 1;
}

Console.WriteLine("unknown command");
return 2;
