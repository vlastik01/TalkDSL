# Migration gap — NuGet:Microsoft.Identity.Client

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Microsoft.Identity.Client
- **Message:** External NuGet package 'Microsoft.Identity.Client' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

MSAL is a .NET-only library and is not linked into native output. Interactive Microsoft / Azure AD B2C sign-in is not ported; the app's own sign-in branch (e.g. `#signIn`) navigates after local validation.

## Host / emitter notes

- A real OAuth flow needs a platform primitive (ASWebAuthenticationSession / Custom Tabs); `Launcher openUrl:` can open the authorize URL but does not receive the redirect.
- Keep the Microsoft sign-in button branch returning a status message until that primitive exists.
- Subject must stay `NuGet:Microsoft.Identity.Client` so `MatchesResolved` demotes the migrate diagnostic.
