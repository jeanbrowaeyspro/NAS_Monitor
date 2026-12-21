# NAS Monitor

Petit utilitaire Windows qui surveille un NAS Synology depuis la zone de notification, l'allume (Wake-on-LAN) et l'éteint (API DSM).

## Fonctionnalités

- Icône de NAS dans la zone de notification : verte en ligne, rouge hors ligne, grise pendant la vérification.
- Notification quand le NAS passe en ligne ou hors ligne.
- Info-bulle : adresse, état et occupation des disques.
- Menu de l'icône : statut, Vérifier maintenant, Allumer, Éteindre, Paramètres, Rechercher les mises à jour, Nouveautés, À propos, Quitter.
- Interface en français ou en anglais, thème clair, sombre ou celui de Windows.
- Mise à jour automatique depuis GitHub.

## Installation

1. Télécharger `NAS_Monitor.exe` depuis la page [Releases](https://github.com/jeanbrowaeyspro/NAS_Monitor/releases).
2. Le lancer. S'il manque le runtime .NET Desktop 10, NAS Monitor propose de le télécharger et de l'installer.
3. Accepter l'installation : NAS Monitor s'installe pour l'utilisateur courant, sans droits administrateur, dans `%LOCALAPPDATA%\Programs\NAS_Monitor`.

Au premier lancement sans configuration, la fenêtre Paramètres s'ouvre.

**Ancienne version Python** : si `nas_config.enc` se trouve à côté de `NAS_Monitor.exe` au premier lancement, ses paramètres sont repris une fois pour toutes et l'ancien démarrage avec Windows est retiré. Le fichier peut ensuite être supprimé.

## Configuration du NAS (DSM)

### Allumer le NAS (Wake-on-LAN)
- Dans DSM : **Panneau de configuration > Matériel et alimentation > Général**, cocher "Activer WOL sur réseau local".
- Le NAS doit être relié en Ethernet.
- L'adresse MAC est détectée automatiquement dès que le NAS est vu en ligne. Le bouton "Détecter" des Paramètres force la détection (NAS allumé). Sinon, elle se lit dans **Panneau de configuration > Centre d'infos > Réseau** ou sur l'étiquette du NAS.

### Éteindre le NAS (API DSM)
- Créer de préférence un compte DSM dédié (l'extinction demande les droits administrateur).
- Renseigner le port (5001 en HTTPS, 5000 en HTTP), l'identifiant et le mot de passe. Le bouton "Tester la connexion" vérifie que le NAS répond.
- **Double authentification** : à la première extinction, NAS Monitor demande le code de l'application d'authentification, puis mémorise le jeton d'appareil de confiance fourni par le NAS. Les fois suivantes, aucun code n'est demandé.
- **Machine virtuelle en marche** : DSM refuse l'extinction tant qu'une machine virtuelle tourne dans Virtual Machine Manager. NAS Monitor le signale, il faut l'arrêter puis réessayer.
- Le certificat HTTPS du NAS n'est pas vérifié (certificat auto-signé courant sur un NAS domestique). Le trafic reste chiffré.

## Démarrage avec Windows et raccourcis

Cases des Paramètres, disponibles une fois NAS Monitor installé. Au démarrage de Windows, NAS Monitor s'ouvre dans la zone de notification seule. Un second lancement n'ouvre pas une seconde instance.

## Mises à jour

NAS Monitor vérifie à son démarrage, puis à la demande (menu de la zone de notification), s'il existe une nouvelle version et la propose avec ses nouveautés. "Ignorer cette version" ne la propose plus automatiquement, la recherche manuelle du menu la montre toujours. Seule la dernière version en ligne est proposée. La case "Inclure les versions d'essai" des Paramètres (décochée par défaut) y ajoute les versions X.Y.n.

Numérotation : X.Y pour une version livrée, X.Y.n pour une version d'essai qui prépare la suivante.

## Fichiers

| Contenu | Emplacement |
|---|---|
| Programme | `%LOCALAPPDATA%\Programs\NAS_Monitor\NAS_Monitor.exe` |
| Paramètres (mot de passe chiffré pour l'utilisateur Windows) | `%APPDATA%\NAS_Monitor\settings.json` |
| Journal, un fichier par jour, 14 jours | `%LOCALAPPDATA%\NAS_Monitor\logs` |

En cas de problème, le journal contient le détail des erreurs (réponses de DSM, codes d'erreur). Le menu À propos ouvre ces dossiers.

## Désinstallation

Menu Paramètres, bouton "Désinstaller" : retire le démarrage avec Windows, les raccourcis, les paramètres et le programme. Le journal est conservé.

## Développement

- C# / WPF, .NET 10. `src\NasMonitor.Core` (logique sans interface), `src\NasMonitor` (application), `src\NasMonitor.Launcher` (lanceur .NET Framework 4.8 qui embarque l'application et vérifie le runtime), `tests\NasMonitor.Tests` (xUnit).
- `build.cmd` produit `dist\NAS_Monitor.exe` et son empreinte SHA-256. Tests : `dotnet test NAS_Monitor.slnx`.
- Version unique dans `Versions.props`, rubrique `## [X.Y.n]` ou `## [X.Y]` dans `CHANGELOG.md`. Travail sur la branche `essai`, `main` ne porte que les livraisons. Publication par `publier.cmd` (script commun, réglages dans `publication.json`), `publier.cmd -Verifier` pour les seuls contrôles.
- Icônes générées par `dotnet run build_tools\MakeIcon.cs`.
