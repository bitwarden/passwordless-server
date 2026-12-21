# End-to-end test

A software passkey authenticator that registers real passkeys against a running passwordless-server, then
checks that a fresh fido2-net-lib instance can verify every original passkey using only the export file.
Test-only: it stores generated private keys in the keys file. Never point it at a production application.

```sh
# 1. Run passwordless-server locally (Development mode seeds an app called "test"). The server targets .NET 9;
#    with only .NET 10 installed, set "rollForward": "latestMajor" in a *copy* of its global.json and run
#    with DOTNET_ROLL_FORWARD=Major.
cd passwordless-server/src/Api
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:7001 dotnet run

# 2. Register 1,050 users (crosses the API's 1,000-user listing limit)
dotnet run --project tests/e2e -- register http://localhost:7001/ \
  test:secret:a679563b331846c79c20b114a4f56d02 test:public:2e728aa5986f4ba8b073a5b28a939795 1050 /tmp/keys.json

# 3. Export (users.txt = every userId in /tmp/keys.json, plus alias-only-user)
dotnet run --project src -- --api-url http://localhost:7001 --user-ids users.txt -o /tmp/export.json

# 4. Verify: exits 0 only if every passkey verifies and the wrong-key control is rejected
dotnet run --project tests/e2e -- verify /tmp/export.json /tmp/keys.json
```
