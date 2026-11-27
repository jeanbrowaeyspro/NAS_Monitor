# NAS Monitor — Synology DS225+

Petit utilitaire Windows avec icône dans le systray pour surveiller et piloter un NAS Synology.

## Fonctionnalités

- Icône dans la barre des tâches : verte (en ligne) / rouge (hors ligne) / grise (vérification en cours)
- Clic sur l'icône → menu :
  - Statut actuel
  - Vérifier maintenant
  - Allumer (Wake-on-LAN)
  - Éteindre le NAS (via l'API DSM)
  - Paramètres
  - Quitter
- Fenêtre Paramètres pour saisir : IP du NAS, adresse MAC, port DSM, identifiant/mot de passe DSM, intervalle de vérification, démarrage automatique avec Windows
- Les informations de connexion sont stockées **chiffrées** dans `nas_config.enc`, à côté du script/exe (aucune saisie de mot de passe maître nécessaire : le déchiffrement est automatique au lancement)

## Installation

1. Installer Python 3.10+ si besoin : https://www.python.org/downloads/
2. Installer les dépendances :
   ```
   pip install -r requirements.txt
   ```
3. Lancer le programme :
   ```
   python nas_monitor.py
   ```

Au premier lancement, comme aucune configuration n'existe encore, la fenêtre Paramètres s'ouvre automatiquement.

## Configuration côté NAS (DSM)

### Wake-on-LAN (allumer le NAS)
- Sur le NAS : **Panneau de configuration > Matériel et alimentation > Général** → cocher "Activer WOL sur réseau local".
- Vérifier que le BIOS/carte mère et le switch/routeur autorisent le WOL (le DS225+ doit être relié en Ethernet, le Wi-Fi ne permet pas le WOL).
- **Tu n'as pas besoin de connaître la MAC toi-même** : le logiciel la détecte automatiquement via la table ARP de Windows dès que le NAS est vu en ligne (lors des vérifications périodiques), et l'enregistre. Tu peux aussi forcer une détection manuelle avec le bouton "Détecter" dans les Paramètres (le NAS doit alors être allumé au moment du clic). Si la détection échoue malgré tout, tu peux toujours saisir la MAC manuellement — elle se trouve dans **Panneau de configuration > Info Centre** ou sur l'étiquette sous l'appareil.

### API DSM (éteindre le NAS)
- Créer si possible un compte DSM dédié avec des droits limités (administrateur nécessaire pour la commande shutdown), plutôt que d'utiliser le compte admin principal.
- Renseigner dans le logiciel : port DSM (5001 en HTTPS par défaut, 5000 en HTTP), identifiant, mot de passe.
- **Double authentification (2FA) activée ?** Aucun problème : la première fois que tu cliques sur "Éteindre le NAS", une petite fenêtre te demandera ton code de double authentification (Google Authenticator, etc.). Une fois validé, le logiciel enregistre un "jeton d'appareil de confiance" fourni par le NAS, chiffré dans `nas_config.enc` — les fois suivantes, l'extinction se fera directement sans redemander de code.
- Si le code OTP est refusé ou si tu changes de NAS/compte, le logiciel redemandera automatiquement un nouveau code.
- **Machine virtuelle en cours d'exécution ?** DSM bloque par sécurité l'extinction du NAS si une VM tourne dans Virtual Machine Manager. Le logiciel le détecte et t'avertit clairement via une notification — à toi d'arrêter la VM manuellement depuis Virtual Machine Manager avant de réessayer.
- Si le NAS utilise un certificat auto-signé en HTTPS, c'est normal que la vérification du certificat soit désactivée dans le script (sinon la connexion échouerait) — le trafic reste chiffré, mais cela rend l'appli vulnérable à une attaque de l'intermédiaire (Man-in-the-middle) sur le réseau local. Pour un usage en LAN domestique, le risque est faible.

## Une seule instance à la fois

Le logiciel empêche de le lancer deux fois en parallèle (que ce soit en `.py` ou en `.exe` compilé) : si tu essaies d'ouvrir une deuxième instance, une fenêtre t'avertit que le programme tourne déjà et te renvoie vers l'icône dans le systray.

## Diagnostic

Le fichier `nas_monitor.log`, créé à côté du programme, enregistre le détail technique de chaque erreur (réponses brutes de l'API DSM, codes d'erreur). Il est effacé à chaque démarrage du logiciel, pour ne contenir que les événements de la session en cours. En cas de problème, ouvre-le et copie son contenu plutôt que de te fier uniquement au message court affiché dans la notification du tray.

## Démarrage automatique avec Windows

Cocher la case "Démarrer automatiquement avec Windows" dans les Paramètres. Cela ajoute une entrée dans le registre Windows (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), supprimée automatiquement si la case est décochée.

**Si tu utilises un .exe compilé (voir section suivante) :** ça fonctionne sans aucune modification, c'est même le cas d'usage prévu — l'entrée de démarrage pointe directement vers ton `.exe`, pas besoin de Python installé. Seule chose à retenir : si tu déplaces le `.exe` après avoir activé l'option, décoche puis recoche la case pour mettre à jour le chemin enregistré dans le registre.

## Créer un exécutable (.exe) — optionnel

Pour éviter d'avoir Python installé sur la machine cible :

```
pip install pyinstaller
pyinstaller --onefile --noconsole --name "NAS Monitor" nas_monitor.py
```

L'exécutable sera généré dans le dossier `dist/`. Le fichier `nas_config.enc` sera alors créé à côté de l'exe.

## Sécurité — points importants

- Le fichier `nas_config.enc` est chiffré avec une clé intégrée au programme : il protège contre une lecture directe du fichier (notepad, copie sur clé USB...), mais pas contre quelqu'un ayant accès au code source du logiciel.
- Si tu veux une protection plus forte (mot de passe maître demandé à chaque démarrage), c'est possible mais nécessite de ressaisir un mot de passe à chaque lancement — n'hésite pas à demander si tu changes d'avis plus tard.
