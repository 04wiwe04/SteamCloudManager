# Development guidelines

## Project philosophy

- Optimize for a single maintainer. Prefer short, readable paths and
  remove duplication before adding new layers. Avoid line-count targets.
- Keep checks focused on changed behavior and safety. Prefer small
  offline checks over adding test infrastructure to the application.

- Keep the application lightweight, compact and easy to maintain.
- Keep the codebase simple. Avoid unnecessary abstractions,
  dependencies, compatibility layers and speculative features.
- Remove obsolete code, unused resources and redundant logic.
- Preserve existing functionality unless explicitly asked to change it.
- Do not introduce unrelated features or redesign the application.
- Keep the repository clean and free of temporary files,
  build artifacts and debugging leftovers.

## Shared application style

- Nitro Mini and Steam Cloud Manager belong to the same
  family of Windows utilities.
- Maintain a consistent visual style, internal architecture,
  coding conventions and publishing workflow across both projects.
- Use the existing applications as references when developing
  new utilities.
- Keep Theme.xaml consistent across projects.
- Preserve the dark blue-gray palette, typography, spacing,
  rounded controls and compact layout.
- Use Segoe UI, 14 px as the default font.
- Keep the application icon and title on the left side of
  the header and language flags on the right.
- Avoid unnecessary animations, decorative elements,
  excessive whitespace and visual clutter.

## Architecture

- Use C#, .NET 10, WPF and XAML for Windows x64.
- Prefer straightforward code-behind and partial classes.
- Separate UI, application logic and platform-specific operations
  into clearly named files.
- Keep the project structure compact.
- Avoid unnecessary frameworks, generic infrastructure
  and excessive file fragmentation.
- Reuse existing code before introducing new abstractions.
- Keep dependencies minimal and locked through packages.lock.json.
- Maintain consistent naming, formatting and access modifiers.
- Write source code comments in English.
- Explain non-obvious implementation decisions only.

## Localization

- Support English and Russian throughout the application.
- Keep language switching inside the application using flag buttons.
- Localize all user-facing text, including dialogs, errors,
  tooltips and tray menus.
- Keep translations concise, natural and consistent.
- Match capitalization and terminology between languages.
- Verify that both languages fit the interface without clipping,
  overlap or unnecessary resizing.

## Build and verification

- Publish a compressed, self-contained, single-file executable.
- Keep native dependencies and required resources embedded.
- Preserve the existing publishing configuration.
- Do not require a separate .NET runtime installation.
- Build in Release configuration with locked dependencies.
- Verify that the build completes without errors or warnings.
- Run relevant offline checks outside the application.
- Do not embed test modes, diagnostic interfaces or development
  switches in the released executable.
- Verify affected functionality and both interface languages.
- Check for regressions, obsolete code and unused dependencies.
- Distinguish tested behavior from unverified behavior.

## GitHub and documentation

- Use English for commits, documentation and release notes.
- Use short, descriptive commit messages.
- Keep the README concise and consistent across projects.
- Include a short overview, requirements, download link,
  screenshot and brief build instructions.
- Avoid exhaustive feature lists, unnecessary explanations
  and lengthy changelogs.
- Keep the GitHub repository description short.
- Keep release descriptions concise and include a screenshot.
- Use screenshots of the actual application with sample data.
- Update screenshots whenever visible interface changes are made.
- Never expose personal information, credentials or private data.
- Keep third-party notices in docs and embed them in the executable.

## Publishing

- Maintain one stable GitHub release.
- Use the permanent lowercase tag `release`.
- Never introduce application version numbers in source files,
  commits, documentation, release titles or executable properties.
- Preserve required dependency and schema versions.
- Keep existing repository URLs and permanent download links.
- Keep executables out of Git.
- Back up the current release before replacing it.
- Update main and move the release tag to the tested commit.
- Replace the executable on the existing release.
- Update the English release description and SHA-256 digest.
- Download the published executable and verify its SHA-256
  against the tested build.
- Verify that main and release point to the same tested commit.
- Remove obsolete release assets, releases and tags after
  successful verification.
- Keep the repository and release page clean.
- Publish only when explicitly requested by the user.

## Steam Cloud Manager

- Use Steam Cloud Manager as the application name in all
  user-facing text.
- Keep the executable name SteamCloudManager.exe.
- Keep the application portable.
- Preserve Steam Cloud save management and Steam Input
  controller layout management.
- Preserve authentication, account verification,
  deletion confirmation and result verification.
- Preserve the optional Windows Credential Manager integration.
- Never store credentials or authentication tokens in plaintext.
- Keep sign-in safety and permanent deletion warnings
  in the documentation and release descriptions.
- Never perform real cloud deletions or sign in to a Steam
  account during automated verification without explicit
  user authorization.
- Use synthetic data for offline tests and screenshots.

## Working with the user

- Communicate with the user in Russian.
- Be concise, direct and technically accurate.
- Inspect the existing implementation before making changes.
- Respect the requested scope and avoid unrelated modifications.
- When the user requests analysis only, do not modify anything.
- When the user requests a proposal before implementation,
  present it and wait for approval.
- Do not claim that functionality has been verified unless
  it has actually been tested.
- Report completed changes, verification results and remaining
  limitations clearly.
- When publishing, complete the entire workflow and verify
  the public result.
