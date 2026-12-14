# Contribuer à CadreCapture

Merci de vouloir aider ! Un bug bien décrit est déjà une vraie contribution.

## Signaler un bug ou proposer une idée

Regarde d'abord si le sujet existe déjà dans les [tickets](https://github.com/tibakaramokochrist-ux/CadreCapture/issues). Sinon, [ouvres-en un](https://github.com/tibakaramokochrist-ux/CadreCapture/issues/new/choose) : le formulaire te guide.

Pour une faille de sécurité, suis plutôt la [politique de sécurité](SECURITY.md).

## Modifier le code

Il faut Windows 11, et ffmpeg pour tester la vidéo (`winget install Gyan.FFmpeg`). Le compilateur est déjà dans Windows.

1. Fais un *fork* du dépôt, puis crée une branche.
2. Fais ton changement dans `src/`. Le rôle de chaque fichier est expliqué dans le [README](README.md#sous-le-capot).
3. Fabrique l'application :

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

4. Lance les essais :

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -TestsOut .\Tests.exe
   .\Tests.exe
   ```

5. Ouvre CadreCapture et vérifie ton changement à la main.
6. Ouvre une pull request qui explique le problème et ta solution.

Pour un gros changement, ouvre d'abord un ticket pour en discuter : ça évite de travailler pour rien.

## Quelques règles

- Un seul sujet par pull request.
- Pas de nouvelle dépendance : le projet doit se fabriquer avec ce que Windows contient déjà.
- Le compilateur fourni avec Windows s'arrête à **C# 5**. Les écritures plus récentes, comme `$"..."` ou `?.`, ne passent pas.
- Ne mets pas `CadreCapture.exe` ni `Tests.exe` dans tes commits.

En participant, tu acceptes le [code de conduite](CODE_OF_CONDUCT.md) et la publication de ton code sous [licence MIT](LICENSE).
