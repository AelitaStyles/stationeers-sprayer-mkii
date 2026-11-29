# Contributing

## Workflow

- **Bug fixes and small improvements:** open a pull request directly.
- **New features or breaking changes:** open an issue first to discuss the change before writing code.

## Building and Testing

- Match the existing code style (tabs, file-scoped namespaces, MIT licence header on new C# files).
- Verify `dotnet build -c Release` succeeds with 0 warnings and 0 errors.
- There is no automated test suite; deploy with `./deploy.sh` and test changes in-game.

## AI Policy

- **Code:** strictly "you break it, you own it". If you use AI tools, you are still responsible for understanding every line and answering questions in review; PRs without genuine understanding or testing will be closed.
- **Visual assets:** AI-generated artwork and visual assets are not accepted.

## Conduct and Licence

Be respectful and constructive in issues, pull requests, and reviews.

Contributions are licensed under the [MIT License](LICENSE).
