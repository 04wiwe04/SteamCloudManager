# Publishing

- Maintain one stable GitHub release. Use **Steam Cloud Manager** for the release title, headings and user-facing text. Keep the executable name `SteamCloudManager.exe` and existing repository URLs unchanged. Use the permanent lowercase tag `release`.
- Do not add application version numbers to source files, commits, release titles, documentation or executable properties. Preserve required dependency and schema versions.
- Build and run offline checks outside the application before publishing. Keep language selection in the UI. Keep the executable out of Git.
- Back up the current release, update main, move the release tag to the tested commit, and replace the executable on the existing release. Update its English notes and SHA-256 digest. Do not create numbered releases or tags.
- Verify that the public download matches the tested file and the tag points to the published source. Remove obsolete release tags after verification.
