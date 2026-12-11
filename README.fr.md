<p align="center"><img src="img/GGCalendar_logo.jpg" alt="Logo de GGCalendar" width="128"></p>

<p align="center"><a href="https://github.com/giansalvo/GGCalendar/actions/workflows/ci.yml"><img src="https://github.com/giansalvo/GGCalendar/actions/workflows/ci.yml/badge.svg" alt="État de la CI"></a></p>

<h1 align="center">GGCalendar</h1>

<p align="center">Agenda pour Windows 11 avec synchronisation Google Agenda.</p>

<p align="center">
  <a href="https://github.com/giansalvo/GGCalendar/releases/latest">Télécharger la dernière version</a> ·
  <a href="https://profgusinu.altervista.org/GGCalendar/fr/index.html">Site</a> ·
  <a href="https://profgusinu.altervista.org/GGCalendar/fr/privacy.html">Confidentialité</a> ·
  <a href="https://profgusinu.altervista.org/GGCalendar/fr/terms.html">Conditions</a> ·
  <a href="LICENSE">Licence GPL v3 ou ultérieure</a>
</p>

<p align="center">🌐 <a href="README.md">Italiano</a> · <a href="README.en.md">English</a> · <a href="README.de.md">Deutsch</a> · <a href="README.es.md">Español</a> · Français</p>

---

## Fonctionnalités

- Vues jour, semaine, 6 jours, mois, année et programme
- Gestion des événements par glisser-déposer
- Événements récurrents
- Synchronisation avec un ou plusieurs comptes Google Agenda, avec gestion des conflits
- Alarmes avec sons, durée et report personnalisables
- Alarmes partagées avec [GGCalendar Mobile](https://github.com/giansalvo/GGCalendarMobile) pour Android
- Partage d'un événement : WhatsApp, Telegram, e-mail, fichier, presse-papiers et les autres applications de Windows
- Possibilité de joindre des fichiers à un événement au moyen d'un lien
- Rappels avec notification et mode alarme
- Recherche avancée d'un événement d'après le texte du titre ou de la description
- Création et suppression d'agendas sur les comptes Google
- Barre d'état toujours visible avec l'indicateur de synchronisation
- Agendas locaux, importation et exportation de fichiers `.ics`
- Choix de la police de caractères de l'application
- Démarrage avec Windows, masqué dans la zone de notification
- Mode incognito (Ctrl+H) qui masque les titres et les agendas
- Raccourcis clavier pour toutes les vues (F1 pour l'aide)
- Thème clair et sombre
- Interface en italien, anglais, allemand, espagnol et français

## Installation

Téléchargez `GGCalendar-v<version>-Setup.exe` depuis la page [Releases](https://github.com/giansalvo/GGCalendar/releases/latest) et exécutez-le. Le programme d'installation parle la langue de Windows si c'est l'une des cinq ci-dessus (anglais sinon).

- Prérequis : Windows 11 64 bits. Le runtime .NET est inclus, aucun autre composant n'est nécessaire.
- Par défaut, il s'installe uniquement pour l'utilisateur courant, sans droits d'administrateur.
- Le programme d'installation n'est pas signé numériquement : si Windows SmartScreen affiche « Windows a protégé votre ordinateur », choisissez **Informations complémentaires → Exécuter quand même**.

Vous pouvez aussi installer GGCalendar depuis le [Microsoft Store](https://apps.microsoft.com/detail/9P7DN2XBNFW6), qui le met à jour automatiquement.

Les données de l'application sont dans `%AppData%\GGCalendar` et ne sont pas supprimées par la désinstallation.

## Compiler à partir du code source

Prérequis : [.NET SDK 10](https://dotnet.microsoft.com/download) sous Windows.

```powershell
git clone https://github.com/giansalvo/GGCalendar.git
cd GGCalendar
dotnet run --project src/GGCalendar.App
dotnet test
```

### Identifiants Google

Les identifiants OAuth de l'application officielle ne sont pas dans le dépôt. Pour utiliser la synchronisation avec une version compilée par vous, il faut votre propre projet Google Cloud :

1. Dans la [Google Cloud Console](https://console.cloud.google.com/), activez la **Google Calendar API**.
2. Configurez l'écran de consentement OAuth avec le champ d'application `https://www.googleapis.com/auth/calendar`.
3. Créez un ID client OAuth de type **Application de bureau** et téléchargez le fichier JSON.
4. Copiez le fichier dans un dossier `OAuth/` à la racine du dépôt, avec un nom commençant par `client_secret` (le dossier est exclu de git) : il sera inclus dans l'exécutable à la compilation.

Vous pouvez aussi saisir l'ID client et le secret dans l'application, dans *Paramètres → Comptes Google → Avancé*.

### Créer le programme d'installation

Nécessite [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`) et les identifiants Google décrits ci-dessus.

```powershell
.\installer\build-installer.ps1
```

Le script publie l'application autonome pour `win-x64` et crée `website/downloads/GGCalendar-v<version>-Setup.exe`, en prenant la version dans `InformationalVersion` de `src/GGCalendar.App/GGCalendar.App.csproj`.

## Structure du projet

| Dossier | Contenu |
|---|---|
| `src/GGCalendar.Core` | Modèles, récurrences (RRULE), analyseur et écrivain ICS, calcul des rappels, disposition des événements qui se chevauchent, textes dans les cinq langues (`Localization`) |
| `src/GGCalendar.Data` | Stockage SQLite des agendas et des événements, file des modifications à envoyer, paramètres, état des rappels |
| `src/GGCalendar.Providers.Google` | Connexion OAuth (PKCE, redirection en loopback) et client des API Google Agenda |
| `src/GGCalendar.App` | Interface [Avalonia](https://avaloniaui.net/) (MVVM), synchronisation, notifications et sons |
| `tests/GGCalendar.Core.Tests` | Tests xUnit |
| `installer` | Script Inno Setup et script de construction du programme d'installation |
| `website` | Site de présentation, politique de confidentialité et conditions, en cinq langues |

## Confidentialité

GGCalendar n'a pas de serveurs propres et ne collecte pas de télémétrie. Vos données restent sur votre ordinateur et, si vous connectez un compte Google, circulent uniquement entre l'ordinateur et Google. Les détails sont dans la [politique de confidentialité](https://profgusinu.altervista.org/GGCalendar/fr/privacy.html) ; les conditions d'utilisation dans les [conditions d'utilisation](https://profgusinu.altervista.org/GGCalendar/fr/terms.html). Les textes italiens font foi.

## Licence

Copyright © 2026 Giansalvo Gusinu.

GGCalendar est un logiciel libre : vous pouvez le redistribuer et/ou le modifier selon les termes de la GNU General Public License publiée par la Free Software Foundation, soit la version 3 de la licence, soit (à votre choix) toute version ultérieure. Il est distribué dans l'espoir qu'il sera utile, mais **sans aucune garantie**, pas même la garantie implicite de qualité marchande ou d'adéquation à un usage particulier. Le texte complet se trouve dans le fichier [LICENSE](LICENSE).

### Termes additionnels (GPL v3, section 7)

Le nom « GGCalendar » et le logo (fichiers `img/GGCalendar.jpg`, `img/GGCalendar_logo.jpg`, `src/GGCalendar.App/Assets/GGCalendar.ico`, `src/GGCalendar.App/Assets/GGCalendar_logo.jpg`, `website/assets/logo.jpg`) identifient l'application originale de l'auteur :

- conformément à la section 7(e), la licence ne confère aucun droit d'utilisation du nom et du logo comme marques ;
- conformément à la section 7(c), celui qui distribue une version modifiée doit utiliser un nom et un logo différents, afin qu'elle ne soit pas confondue avec l'original. Il est permis d'indiquer qu'elle dérive de GGCalendar.
