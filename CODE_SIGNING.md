# Code signing policy

*Version française plus bas.*

**Status: CadreCapture is not signed yet.** We are preparing an application to [SignPath Foundation](https://signpath.org), which offers free code signing to open source projects. The rules below will apply to signed releases once the project is accepted. This page will then carry the notice "Free code signing provided by SignPath.io, certificate by SignPath Foundation".

## Roles

The project is maintained by one person.

- Committer and reviewer: [tibakaramokochrist-ux](https://github.com/tibakaramokochrist-ux)
- Approver: [tibakaramokochrist-ux](https://github.com/tibakaramokochrist-ux)

Changes proposed by anyone else are reviewed by the maintainer before they are merged. Every signing request is approved by hand.

## What gets signed

Only `CadreCapture.exe`, built by [GitHub Actions](.github/workflows/build.yml) from the source code in this repository. ffmpeg is a separate program: it is not included and will not be signed by this project.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. Screenshots, recordings and settings stay on the computer.

## Uninstall

See [Désinstaller](README.md#désinstaller).

---

# Politique de signature du code

**État : CadreCapture n'est pas encore signé.** Nous préparons une demande auprès de [SignPath Foundation](https://signpath.org), qui signe gratuitement des projets open source. Les règles ci-dessous s'appliqueront aux versions signées, une fois le projet accepté.

- **Rôles :** [tibakaramokochrist-ux](https://github.com/tibakaramokochrist-ux) tient le projet, relit les changements proposés par d'autres et approuve chaque signature à la main.
- **Fichier signé :** seulement `CadreCapture.exe`, fabriqué par [GitHub Actions](.github/workflows/build.yml) à partir du code de ce dépôt. ffmpeg est un programme à part.
- **Vie privée :** CadreCapture n'envoie aucune information sur le réseau. Tes captures et tes réglages restent sur ton PC.
