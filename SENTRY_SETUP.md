# Sentry monitoring for TNBCY

TNBCY uses the official Sentry Godot SDK **2.4.0** for Godot 4.7.2, C#/.NET 9, and Android.

## Install the SDK for local Godot development

From the repository root, run:

```bash
bash tools/install-sentry.sh
```

The installer downloads the official release from [getsentry/sentry-godot](https://github.com/getsentry/sentry-godot/releases/tag/2.4.0) into `addons/sentry/`. That directory is intentionally ignored by Git because it contains platform binaries. The GitHub Actions Android build runs the same installer automatically and caches the SDK.

The project file imports `addons/sentry/dotnet/Sentry.Godot.props` when present, which brings in the managed Sentry SDK and Godot integration.

## Project configuration

The Sentry DSN is configured in `project.godot`. Auto initialization is enabled, errors are sampled at 100%, and tracing is sampled at 10% for the current development environment.

## Android export

Sentry's Android integration requires Godot's Gradle build system. The Android export preset enables Gradle, and CI installs the matching Android build template before exporting.

## Important

The DSN is a public client key intended to be embedded in the game; it is not an authentication token. Never place a Sentry auth token in the game or repository.

## Readable C# stack traces

Sentry needs the .NET Portable PDB debug symbols to show C# file names and line numbers, especially for Android release builds. The project is configured to upload PDB symbols automatically during the build when the `SENTRY_AUTH_TOKEN` environment variable is present. Source files are not uploaded.

To enable this, create an organization auth token in Sentry with the minimum permissions required for debug-file uploads, then save it in GitHub under **Settings → Secrets and variables → Actions** as `SENTRY_AUTH_TOKEN`. The workflow checks only whether the secret is present; it never prints or commits its value. Do not paste the token into chat or the repository.
