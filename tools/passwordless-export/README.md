# passwordless-export

A command-line tool that exports your application's data from **Bitwarden Passwordless.dev** so you can move to another passkey provider, or to a self-hosted Passwordless.dev server, without losing your users' passkeys.

---

## Contents

- [What gets exported](#what-gets-exported)
- [Before you start](#before-you-start)
- [Step-by-step instructions](#step-by-step-instructions)
- [Apps with 1,000 or more users](#apps-with-1000-or-more-users)
- [All options](#all-options)
- [Keeping your data safe](#keeping-your-data-safe)
- [The export file format](#the-export-file-format)
- [Migrating your passkeys](#migrating-your-passkeys)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)

---

## What gets exported

The tool only **reads** data. It never changes or deletes anything in your Passwordless.dev application.

| Data | Included | Notes |
| --- | --- | --- |
| **Passkeys** (credentials) | ✅ | Credential ID, **public key**, user handle, signature counter, relying party ID, origin, authenticator model (AAGUID), created and last-used dates, device, country, nickname, and backup flags. This is everything another provider needs to keep accepting your users' existing passkeys. |
| **User IDs** | ✅ | The IDs your own system gave each user when they registered. |
| **Aliases** (e.g. usernames or emails used to sign in) | ✅ / ⚠️ | Readable aliases are exported as-is. **Hashed aliases can't be reversed:** only the hash is exported. Aliases are hashed unless you explicitly registered them with `hashing: false`. You'll need to rebuild the alias-to-user mapping from your own user database. |
| **Sign-in settings** (authentication configurations) | ✅ | Token lifetime and user-verification settings for `sign-in`, `step-up` and any custom purposes. |
| **Authenticator allow/block list** | ✅ | Only on plans that include attestation. Otherwise it's exported as `null`. |
| Private keys | ❌ | **Never stored by Passwordless.dev.** They stay on your users' devices, which is why passkeys can be migrated at all. |
| API keys, event logs, billing, usage reports | ❌ | Not needed to migrate, and in the case of API keys, not safe to export. |

---

## Before you start

You need two things:

1. **The tool.** Download the file for your computer from **[TODO: releases link]**:

   | Your computer | Download |
   | --- | --- |
   | Mac (Apple Silicon: M1 and newer) | `passwordless-export-osx-arm64.tar.gz` |
   | Mac (Intel) | `passwordless-export-osx-x64.tar.gz` |
   | Windows | `passwordless-export-win-x64.zip` |
   | Linux | `passwordless-export-linux-x64.tar.gz` (or `-linux-arm64`) |

   You don't need to install anything else; the tool is a single file.

   **Check your download** against the `SHA256SUMS` file on the release page:

   ```sh
   # macOS / Linux
   shasum -a 256 passwordless-export-osx-arm64.tar.gz

   # Windows (PowerShell)
   Get-FileHash .\passwordless-export-win-x64.zip -Algorithm SHA256
   ```

   The result must match the line for your file in `SHA256SUMS`. If it doesn't, **don't run it**.

2. **An API secret for your application.** Secrets are only shown once, when they're created, so the easiest option is to make a new one just for this export:
   1. Sign in to the admin console at **[TODO: admin console URL]**.
   2. Open your application and go to **Settings → API key management**.
   3. Click **Create** and choose a **secret** key. When asked for scopes, tick **only `token_verify`**. The export doesn't need either scope, so this gives the key the least it can do if it leaks. Copy the key: it looks like `myapp:secret:11f8dd7733744f2596f2a28544b5fbc4`.
   4. When you've finished exporting, come back and **lock** and then **delete** that key.

   > Use the **secret** key, not the public key (`myapp:public:…`). The tool will tell you if you've pasted the wrong one.

If you have **more than one application**, run the tool once per application, each with that application's secret.

---

## Step-by-step instructions

### macOS / Linux

```sh
# 1. Unpack the download
tar -xzf passwordless-export-osx-arm64.tar.gz

# 2. Run it
./passwordless-export
```

### Windows (PowerShell)

```powershell
# 1. Unpack the download
Expand-Archive .\passwordless-export-win-x64.zip -DestinationPath .

# 2. Run it
.\passwordless-export.exe
```

### What you'll see

The tool asks for your API secret. Paste it and press **Enter**. Nothing appears while you type or paste; that's deliberate.

```text
passwordless-export 1.0.0
Paste your API secret (input is hidden) and press Enter:
Application: myapp   API: https://v4.passwordless.dev/
Fetching user list…
  The API listed 412 user(s).
Fetching application settings…
Exporting credentials and aliases for 412 user(s)…
  412 / 412 users processed

Export complete.
  Users:        412
  Passkeys:     587
  Aliases:      412 (0 with readable values)
  File:         /Users/you/passwordless-export-myapp-20261208T091200Z.json
  SHA-256:      390801a0c8de60a66808c7a6695fe1f1685cd0a52071b3a618e91f50a509b3fa
  Warning: 412 alias(es) were stored hashed, so only the hash is exported; …
```

That's it. Your export is the `.json` file shown on the `File:` line. Keep the **SHA-256** value with it, so you can later confirm the file hasn't been changed or corrupted.

Choose where the file goes with `--output`:

```sh
./passwordless-export --output ~/secure/myapp-export.json
```

### Running it from a script

For automation, provide the secret without the prompt, in one of these ways:

```sh
# From an environment variable
export PASSWORDLESS_API_SECRET='myapp:secret:…'
./passwordless-export

# From a file (make it readable only by you)
chmod 600 secret.txt
./passwordless-export --secret-file secret.txt

# Piped in, e.g. from a secrets manager
bws secret get <secret-id> | jq -r .value | ./passwordless-export
```

For security, the secret **can't** be passed as a command-line argument, because it would end up in your shell history and be visible to other users in process listings.

### Self-hosted Passwordless.dev

Point the tool at your own server:

```sh
./passwordless-export --api-url https://passwordless.mycompany.com
```

`https://` is required. Plain `http://` is only accepted for `localhost`.

---

## Apps with 1,000 or more users

The Passwordless.dev API can only list the **first 1,000 users** of an application. If your app has that many or more, the tool stops before writing anything and says so (exit code `4`). It doesn't silently give you an incomplete export.

To export everyone, give it the full list of user IDs from **your own user database**, one per line:

```text
# users.txt: blank lines and lines starting with # are ignored
c8a32e5b-46d3-4808-ae10-16d3e26ff6f9
107fb578-9559-4540-a0e2-f82ad78852f7
…
```

```sh
./passwordless-export --user-ids users.txt
```

These are the same `userId` values your backend sent to Passwordless.dev when users registered. The tool combines your list with the API's list and removes duplicates. IDs in your file that have no passkeys or aliases (for example, users who never set up a passkey) are skipped and counted in the summary.

If you only want the users the API lists, add `--allow-partial`. The export is then marked `"complete": false`.

---

## All options

```text
passwordless-export [options]

  -o, --output <path>      Where to write the export.
                           Default: passwordless-export-<appId>-<UTC timestamp>.json
      --user-ids <path>    Text file of user IDs (one per line) to export in addition
                           to those the API lists. Needed for apps with 1,000+ users.
      --api-url <url>      API base URL. Default: https://v4.passwordless.dev
      --secret-file <path> Read the API secret from the first line of this file.
      --concurrency <n>    Parallel requests, 1-16. Default: 4
      --allow-partial      Write the export even if it may be missing users.
      --force              Overwrite the output file if it already exists.
      --version            Print the version and exit.
  -h, --help               Print this help and exit.
```

| Exit code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Error (network, API, or file). Nothing was written; safe to retry. |
| `2` | Invalid options or secret |
| `3` | The API rejected the secret |
| `4` | The export would be incomplete; see [Apps with 1,000 or more users](#apps-with-1000-or-more-users) |
| `130` | Cancelled with Ctrl+C. Nothing was written. |

---

## Keeping your data safe

The export doesn't contain passwords or private keys, but it **does** contain your users' identifiers and possibly email addresses, which are personal data. Treat it accordingly.

**What the tool does to protect your data:**

- **Read-only.** It only makes `GET` requests and can't change or delete anything.
- **The secret stays out of sight.** It's never accepted as a command-line argument, never printed, and never written to the export. The interactive prompt hides what you type.
- **HTTPS only**, with standard certificate checks that can't be turned off.
- **Doesn't follow redirects**, so your secret can't be forwarded to a different server.
- **Private file permissions.** On macOS and Linux, the export is created readable only by you (`chmod 600`).
- **No half-written files.** The export is written to `<file>.partial` and only renamed once it's complete. If anything fails or you press Ctrl+C, the partial file is deleted.
- **Won't overwrite existing files** unless you pass `--force`.
- **No third-party dependencies.** It's built only on the .NET runtime, to keep the supply chain small.
- **Retries politely.** It waits and retries on rate limits (HTTP 429) and temporary server errors, and honors `Retry-After`.

**What you should do:**

- Run it on a trusted, up-to-date machine, and save the file to an encrypted disk or access-controlled storage.
- On **Windows**, the file gets the default permissions of the folder you save it to. Choose a folder only you can access.
- Don't email the file or post it in chat. Share it only through your organization's approved secure transfer method.
- **Lock and delete the API secret** you created for the export once you're finished.
- **Delete the export** once your migration is complete and verified.

---

## The export file format

One JSON file per application:

```jsonc
{
  "format": "passwordless.dev-export",
  "formatVersion": 1,
  "exportedAt": "2026-12-08T09:12:00.0000000Z",
  "tool": "passwordless-export/1.0.0",
  "source": { "apiUrl": "https://v4.passwordless.dev/", "appId": "myapp" },

  "settings": {
    "authenticationConfigurations": [ { "purpose": "sign-in", "timeToLive": 120, … } ],
    "authenticators": null   // or { "allowed": [...], "blocked": [...] }
  },

  "users": [
    {
      "userId": "c8a32e5b-46d3-4808-ae10-16d3e26ff6f9",
      "aliases": [
        { "userId": "c8a3…", "alias": "<base64 SHA-256 hash>", "plaintext": "fred@example.com" }  // plaintext is null if hashed
      ],
      "credentials": [
        {
          "descriptor": { "type": "public-key", "id": "2mgrJ6LPItfxbnVc2UgFPHowNGKaYBm3Pf4so1bsXSk", "transports": [...] },
          "publicKey": "pQECAyYgASFYIPi4M0A+ZFey…",   // COSE_Key, base64
          "userHandle": "YzhhMzJlNWItNDZk…",           // base64 of the userId
          "signatureCounter": 0,
          "attestationFmt": "none",
          "aaGuid": "adce0002-35bc-c60a-648b-0b25f1f05503",
          "rpid": "myapp.example.com",
          "origin": "https://myapp.example.com",
          "createdAt": "2023-04-21T13:33:50.0764103",
          "lastUsedAt": "2023-04-21T13:33:50.0764103",
          "country": "US",
          "device": "Chrome, Mac OS X 10",
          "nickname": "Fred's Macbook Pro",
          "backupState": true,
          "isBackupEligible": true,
          "isDiscoverable": true
        }
      ]
    }
  ],

  "summary": {
    "complete": true,              // false if exported with --allow-partial and users may be missing
    "users": 412, "credentials": 587, "aliases": 412, "aliasesWithPlaintext": 0,
    "userIdsListedByApi": 412, "apiUserListTruncated": false,
    "userIdsFromFile": 0, "userIdsSkippedNoData": 0,
    "warnings": [ … ]
  }
}
```

Credential and alias objects are copied exactly as the API returns them, so any fields not shown above are kept too. Fields with no stored value (for example `descriptor.transports` or `country`) may be missing or empty. All `createdAt` and `lastUsedAt` timestamps are **UTC**, even though they have no `Z` suffix. The `summary` comes last because it's written once all users are done. If it's missing, the file is incomplete.

---

## Migrating your passkeys

A passkey is a key pair: the **private key** stays on the user's device, and Passwordless.dev stores only the **public key**. Any WebAuthn server that has the public key, credential ID and user handle can verify that passkey. So you can migrate **without asking your users to re-register**, as long as:

1. **Your website's domain stays the same.** Passkeys are tied to the relying party ID (`rpid`, usually your domain). If you change domains, users will have to register new passkeys.
2. **Your new provider accepts imported credentials**, or you run your own WebAuthn server (for example, with [fido2-net-lib](https://github.com/passwordless-lib/fido2-net-lib), the library Passwordless.dev is built on).

To import, map each credential to the new system's fields:

| Export field | WebAuthn meaning |
| --- | --- |
| `descriptor.id` | Credential ID (base64url) |
| `publicKey` | Credential public key, COSE_Key format (base64) |
| `userHandle` / `userId` | User handle: which account the passkey belongs to |
| `signatureCounter` | Last known sign count (used to detect cloned authenticators) |
| `rpid` / `origin` | Relying party ID and origin the passkey was registered for |
| `descriptor.transports` | Transport hints (usb, nfc, ble, internal, hybrid), if stored. Optional: browsers work without them. |

If your new provider **can't** import credentials, a common approach is to run both side by side for a while: keep signing users in with Passwordless.dev, then prompt each one to register a new passkey with the new provider.

---

## Troubleshooting

| Message | What to do |
| --- | --- |
| `That is your application's PUBLIC key` | You pasted `myapp:public:…`. Use a **secret** key instead (see [Before you start](#before-you-start)). |
| `The API rejected the secret` | Check you copied the whole secret, for the right application, and that the key hasn't been locked or deleted. |
| `The API only lists the first 1,000 users…` | See [Apps with 1,000 or more users](#apps-with-1000-or-more-users). |
| `… already exists` | Choose a different `--output` file, or add `--force` to overwrite. |
| `Could not reach …` | Check your internet connection, proxy settings (the tool respects `HTTPS_PROXY`), and `--api-url`. |
| `Could not establish a secure connection …` | Your computer doesn't trust the server's HTTPS certificate. On a corporate network this is usually a traffic-inspection proxy; ask IT, or run the tool from another network. For self-hosted servers, make sure the certificate is issued by a trusted authority. The tool never skips certificate checks. |
| `refuses to follow` a redirect | `--api-url` is probably wrong. Use the exact API address, e.g. `https://v4.passwordless.dev`. |
| macOS says the app "cannot be opened" | **[TODO: depends on whether release binaries are signed and notarized; see Building from source.]** |

---

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
# Run directly
dotnet run --project src -- --help

# Build release binaries for every platform into ./dist (with SHA256SUMS)
./publish.sh
```

### Maintainer checklist before publishing a release

- [ ] Fill in every **TODO** in this README (links, macOS signing note).
- [ ] Code-sign the Windows binaries and sign and notarize the macOS binaries, so customers don't have to bypass OS security warnings.
- [ ] Publish `SHA256SUMS` alongside the binaries (ideally signed).
- [ ] Test against a real hosted application with real data. It has so far been tested against a local passwordless-server (see below) and only checked for connection and authentication against hosted `v4.passwordless.dev`.
- [ ] Test the Windows and Linux binaries. Only macOS (Apple Silicon) has been run.

### How it was tested

The tool was run against a real local `passwordless-server`, using the `test` app the server seeds in development mode. A scripted software authenticator registered 1,060 real passkeys for 1,050 users, through the normal `/register` flow. Some aliases were hashed and some plaintext, some users had two passkeys, one user had an alias but no passkey, and some passkeys had been used to sign in. The export was then fed to a fresh, empty instance of [fido2-net-lib](https://github.com/passwordless-lib/fido2-net-lib), the same WebAuthn library the server uses, standing in for "the new provider". That instance verified a sign-in from **every one of the 1,060 original passkeys** using only the exported data, and rejected a signature made with the wrong key.

Also covered:
- the 1,000-user listing limit, with no user list (refused), `--allow-partial`, and `--user-ids`
- a key with only the `token_verify` scope
- a locked key
- an untrusted HTTPS certificate
- redirects, rate limiting (HTTP 429) and retries
- Ctrl+C cleanup, overwrite protection, and file permissions
