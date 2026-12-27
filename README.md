<div align="center">

<img src="docs/icone.png" width="104" alt="Icône de CadreCapture">

# CadreCapture

**Trace une zone, capture-la en photo ou en vidéo, glisse-la dans ton montage.**

Un outil de capture d'écran pour Windows, pensé pour les vidéastes.

![Windows 11](https://img.shields.io/badge/Windows-11-1E9BD7?style=flat-square)
![C#](https://img.shields.io/badge/C%23-WPF-181A1F?style=flat-square)
![Formats](https://img.shields.io/badge/formats-9%3A16%20%C2%B7%2016%3A9%20%C2%B7%201%3A1%20%C2%B7%204%3A5%20%C2%B7%204%3A3-D92D34?style=flat-square)

### [⬇️ Télécharger pour Windows](https://github.com/tibakaramokochrist-ux/CadreCapture/releases/latest/download/CadreCapture.exe)

<img src="docs/apercu.png" width="100%" alt="Le cadre 9:16, la barre d'outils et la poche ouverte à droite">

</div>

## En bref

| | |
|---|---|
| 🎯 **Sélection libre** | Le coin suit ta souris au pixel près, dans toutes les directions. |
| 📐 **Formats prêts** | 9:16, 16:9, 1:1, 4:5, 4:3 ou libre, d'un clic. |
| 📸 **Photo** | PNG ou JPG, enregistrée et copiée dans le presse-papiers. |
| 🎬 **Vidéo** | MP4 ou GIF, à 30 ou 60 images/s, avec le son du PC et le micro au choix. |
| 💎 **Haute qualité** | Rendu soigné jusqu'en 4K, ou ProRes 422 HQ pour le montage. |
| 👜 **La poche** | Tes captures rangées au bord de l'écran, à glisser dans tes applications. |
| 👻 **Invisible** | Le cadre, la barre et la poche n'apparaissent pas dans tes captures. |

## La sélection

<div align="center">
<img src="docs/selection.gif" width="100%" alt="Animation : la zone suit la souris dans toutes les directions, puis la barre et la poche s'ouvrent">
</div>

Le point où tu cliques reste fixe, le coin opposé reste collé à ta souris. Passe de l'autre côté : la zone se retourne. Une fois posée, elle se règle par ses bords et ses coins, et se déplace avec le rond central.

> [!TIP]
> Garde **Maj** enfoncée pendant le tracé pour imposer le dernier format choisi. Pratique pour un Short en 9:16.

## La poche

Une languette au bord droit de l'écran garde tes 60 captures les plus récentes.

1. **Ouvre-la** d'un clic, ou avec <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>P</kbd>.
2. **Attrape une capture**, ou clique sur plusieurs pour les prendre ensemble.
3. **Lâche-les** dans ton application. Les originaux restent dans la poche.

Une pastille bleue compte les captures que tu n'as pas encore vues. Un double-clic ouvre le fichier.

## La qualité

Pendant l'enregistrement, CadreCapture garde une copie presque parfaite de l'écran. Le rendu soigné se fait après l'arrêt, en arrière-plan : la barre affiche son avancement et tu peux continuer à travailler.

| Rendu | Fichier | Pour quoi faire |
|---|---|---|
| **Rapide** | MP4, HD au maximum | Partager tout de suite |
| **Haute qualité** (par défaut) | MP4, son à 320 kb/s | Publier, ou monter sans alourdir le projet |
| **Montage (ProRes)** | MOV en ProRes 422 HQ, son non compressé | La meilleure image dans un logiciel de montage |

La taille **4K** garde des couleurs plus fines autour du texte et des petits détails. Elle agrandit l'image de ton écran, elle n'invente pas de détails.

> [!IMPORTANT]
> Le ProRes est très lourd : compte 1 à 2 Go par minute en HD, et bien plus en 4K. La haute qualité demande au moins 5 Go libres.

## Installation

Il faut Windows 11.

**1. Télécharge [CadreCapture.exe](https://github.com/tibakaramokochrist-ux/CadreCapture/releases/latest/download/CadreCapture.exe)** et range-le dans un dossier à lui : il y garde ses réglages.

**2. Installe ffmpeg**, utilisé pour la vidéo. Les photos marchent sans. Dans un terminal :

```powershell
winget install Gyan.FFmpeg
```

**3. Ouvre `CadreCapture.exe`.**

> [!IMPORTANT]
> L'application n'est pas encore signée, donc Windows peut réagir à la première ouverture. Deux messages sont possibles :
>
> - **« Windows a protégé votre ordinateur »** : si tu l'as bien téléchargée depuis cette page, clique sur **Informations complémentaires**, puis **Exécuter quand même**.
> - **« Le Contrôle intelligent des applications a bloqué une application »** : ce PC n'accepte pas les applications non signées, et Windows ne permet pas d'exception pour une seule application. Attends une version signée plutôt que de désactiver cette protection. Où on en est : [signature du code](CODE_SIGNING.md).

<details>
<summary><b>La fabriquer soi-même</b></summary>
<br>

Télécharge le projet avec le bouton vert **Code → Download ZIP**, décompresse-le, ouvre un terminal dans son dossier et lance :

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`CadreCapture.exe` apparaît dans le dossier. Aucun logiciel de développement à installer : le script utilise le compilateur déjà présent dans Windows.

</details>

### Désinstaller

1. Clique droit sur l'icône de CadreCapture près de l'heure, puis **Quitter**.
2. Supprime le dossier où tu as rangé `CadreCapture.exe`. Tes réglages, dans `CadreCapture.ini`, partent avec.
3. Tes captures restent dans le dossier `CadreCapture` de ton profil Windows, ou dans celui que tu as choisi. Supprime-le si tu n'en veux plus.

CadreCapture n'installe rien d'autre et n'envoie rien sur Internet.

## Raccourcis

| Raccourci | Action |
|---|---|
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>X</kbd> | Tracer une zone |
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>S</kbd> | Prendre une photo |
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>R</kbd> | Démarrer ou arrêter la vidéo |
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>P</kbd> | Ouvrir ou fermer la poche |
| <kbd>Ctrl</kbd> <kbd>Alt</kbd> <kbd>C</kbd> | Afficher ou cacher l'outil |
| <kbd>Échap</kbd> | Annuler le tracé |

## Réglages

Ils s'ouvrent avec la roue dentée de la barre et sont gardés d'une fois sur l'autre.

| Réglage | Choix |
|---|---|
| Image | PNG, JPG |
| Vidéo | MP4 avec le son, GIF sans le son |
| Rendu | Rapide, haute qualité, montage (ProRes) |
| Fluidité | 30 ou 60 images/s |
| Taille | HD 1080 (un cadre 9:16 donne 1080 × 1920), 4K (2160 × 3840) ou taille réelle |
| Souris en vidéo | Visible, cachée |
| Dossier | Celui de ton choix |

<details>
<summary><b>Où sont mes captures ?</b></summary>
<br>

Dans le dossier `CadreCapture` de ton profil Windows. L'icône de dossier de la barre l'ouvre directement.

Ce n'est pas le dossier Vidéos, car la protection de Windows contre les rançongiciels peut y bloquer les programmes qu'elle ne connaît pas. Si tu choisis un dossier protégé, CadreCapture te prévient et enregistre dans son dossier habituel.

</details>

<details>
<summary><b>La vidéo ne démarre pas</b></summary>
<br>

Vérifie que ffmpeg est installé (étape 2), puis relance CadreCapture. Tu peux aussi poser `ffmpeg.exe` à côté de `CadreCapture.exe`. L'outil a été testé avec ffmpeg 9.1 ; une version trop ancienne ne sait pas filmer l'écran de cette façon.

</details>

<details>
<summary><b>Une application refuse le fichier que je glisse</b></summary>
<br>

Windows bloque le glisser-déposer vers les applications lancées en administrateur. Relance l'application normalement, ou copie la capture depuis la poche et colle-la.

</details>

## Sous le capot

```text
src/
├── App.cs           démarrage, raccourcis, enchaînement des actions
├── Overlay.cs       écran assombri et tracé de la zone
├── FrameWindow.cs   cadre posé, poignées et déplacement
├── Toolbar.cs       barre d'outils et réglages
├── Pocket.cs        la poche
├── FileDrag.cs      glisser-déposer et aperçus
├── ResultCard.cs    fiche affichée après chaque capture
├── Screenshot.cs    photo
├── Recorder.cs      vidéo, avec ffmpeg
├── Audio.cs         son du PC et micro
├── AppLoopback.cs   son du PC pris avant les effets du pilote
├── Geometry.cs      calculs du cadre
├── Settings.cs      réglages et dossier des captures
└── Native.cs        appels à Windows
tests/
└── Tests.cs         essais des calculs du cadre et de l'enregistrement
```

Pour lancer les essais des calculs, sur 200 000 cadres tirés au hasard :

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -TestsOut .\Tests.exe
.\Tests.exe
```

## Code signing policy

CadreCapture n'est pas encore signé. Les règles de signature, les rôles et la vie privée sont dans la [politique de signature du code](CODE_SIGNING.md).

## Licence

[MIT](LICENSE) : tu peux utiliser, modifier et partager ce projet, même dans un produit payant, en gardant la mention de l'auteur.
