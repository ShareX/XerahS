# ShareX Avalonia packages

`Directory.Packages.props` uses Avalonia packages built from [ShareX/Avalonia](https://github.com/ShareX/Avalonia). They are not on nuget.org, so this folder is a NuGet source listed in `NuGet.config`. Fill it once per package version, before the first restore:

```bash
python3 build/ci/fetch_avalonia_packages.py
```

The script downloads the package archive from the GitHub release, checks its SHA-256 and unpacks it here. The packages themselves are ignored by Git.

To move to a new version, push a tag such as `12.1.7-sharex.3` to ShareX/Avalonia, wait for its release, then update `VERSION` and `SHA256` in the script and the versions in `Directory.Packages.props`.
