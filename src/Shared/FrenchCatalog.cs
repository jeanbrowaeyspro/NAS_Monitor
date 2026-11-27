using System.Collections.Generic;

namespace NasMonitor;

/// <summary>
/// Traductions françaises des textes de l'interface, indexées par le texte anglais
/// (<see cref="L.T(string)"/>). Un test vérifie que chaque texte des sources y figure.
/// Fichier lié au lanceur et à l'application : interne à chacun.
/// </summary>
internal static class FrenchCatalog
{
    public static readonly Dictionary<string, string> Texts = new()
    {
        // Mots courants
        ["Yes"] = "Oui",
        ["No"] = "Non",
        ["OK"] = "OK",
        ["Cancel"] = "Annuler",
        ["Close"] = "Fermer",
        ["Install"] = "Installer",
        ["Not now"] = "Pas maintenant",
        ["Later"] = "Plus tard",
        ["Uninstall"] = "Désinstaller",
        ["Open"] = "Ouvrir",
        ["Save"] = "Enregistrer",
        ["Quit"] = "Quitter",
        ["Settings"] = "Paramètres",
        ["About"] = "À propos",
        ["What's new"] = "Nouveautés",
        ["Theme"] = "Thème",
        ["System"] = "Système",
        ["Light"] = "Clair",
        ["Dark"] = "Sombre",
        ["Language"] = "Langue",
        ["{0}: {1}"] = "{0} : {1}",

        // Application
        ["Unexpected error:\n\n{0}"] = "Erreur inattendue :\n\n{0}",
        ["Install NAS Monitor on this PC?\n\nIt will watch your NAS from the notification area and can start with Windows."] = "Installer NAS Monitor sur ce PC ?\n\nIl surveillera votre NAS depuis la zone de notification et pourra démarrer avec Windows.",
        ["The settings of the previous version were recovered."] = "Les paramètres de la version précédente ont été repris.",
        ["NAS Monitor is already running in the notification area."] = "NAS Monitor est déjà lancé dans la zone de notification.",
        ["NAS online."] = "NAS en ligne.",
        ["NAS offline."] = "NAS hors ligne.",
        ["NAS MAC address detected automatically: {0}"] = "Adresse MAC du NAS détectée automatiquement : {0}",
        ["Unknown MAC address, trying to detect it automatically..."] = "Adresse MAC inconnue, tentative de détection automatique...",
        ["Unable to detect the MAC address automatically (the NAS must have been on at least once). Enter it in Settings."] = "Impossible de détecter l'adresse MAC automatiquement (le NAS doit avoir été allumé au moins une fois). Renseignez-la dans Paramètres.",
        ["MAC address detected and saved: {0}"] = "Adresse MAC détectée et enregistrée : {0}",
        ["Wake-on-LAN packet sent to the NAS."] = "Paquet Wake-on-LAN envoyé au NAS.",
        ["Failed to send the Wake-on-LAN packet (invalid MAC address?)."] = "Échec de l'envoi du paquet Wake-on-LAN (adresse MAC invalide ?).",
        ["NAS address, DSM user or password missing in the settings."] = "Adresse du NAS, identifiant ou mot de passe DSM manquant dans les paramètres.",
        ["Shutting down..."] = "Extinction en cours...",
        ["Two-factor authentication code not provided, operation cancelled."] = "Code de double authentification non fourni, opération annulée.",
        ["Shutdown command sent to the NAS."] = "Commande d'extinction envoyée au NAS.",
        ["not configured"] = "non configuré",
        ["online"] = "en ligne",
        ["offline"] = "hors ligne",
        ["checking..."] = "vérification...",
        ["Disk usage: {0}"] = "Occupation disques : {0}",
        ["Uninstall NAS Monitor from this PC?\n\nThe settings, the shortcuts and the start with Windows will be removed."] = "Désinstaller NAS Monitor de ce PC ?\n\nLes paramètres, les raccourcis et le démarrage avec Windows seront supprimés.",
        ["The update check failed:\n\n{0}"] = "La recherche de mise à jour a échoué :\n\n{0}",
        ["NAS Monitor {0} is up to date."] = "NAS Monitor {0} est à jour.",
        ["NAS Monitor {0} is available"] = "NAS Monitor {0} est disponible",

        // Zone de notification
        ["Status: ONLINE"] = "Statut : EN LIGNE",
        ["Status: OFFLINE"] = "Statut : HORS LIGNE",
        ["Status: checking..."] = "Statut : vérification...",
        ["Check now"] = "Vérifier maintenant",
        ["Switch on"] = "Allumer",
        ["Shut down"] = "Éteindre",
        ["Check for updates"] = "Rechercher les mises à jour",

        // Paramètres et double authentification
        ["Use HTTPS"] = "Utiliser HTTPS",
        ["Start with Windows"] = "Démarrer avec Windows",
        ["Desktop shortcut"] = "Raccourci sur le Bureau",
        ["Start menu shortcut"] = "Raccourci dans le menu Démarrer",
        ["Also offer test versions"] = "Proposer aussi les versions d'essai",
        ["NAS connection"] = "Connexion au NAS",
        ["IP address"] = "Adresse IP",
        ["MAC address"] = "Adresse MAC",
        ["Detect"] = "Détecter",
        ["The NAS must be on to detect its MAC address. The MAC address is used to switch it on (Wake-on-LAN)."] = "Le NAS doit être allumé pour détecter son adresse MAC. Elle sert à l'allumer (Wake-on-LAN).",
        ["DSM API (to shut down the NAS)"] = "API DSM (pour éteindre le NAS)",
        ["Port"] = "Port",
        ["User"] = "Identifiant",
        ["Password"] = "Mot de passe",
        ["Show password"] = "Afficher le mot de passe",
        ["Tip: create a dedicated DSM account with limited rights."] = "Conseil : créez un compte DSM dédié avec des droits limités.",
        ["General"] = "Général",
        ["Check interval (s)"] = "Intervalle de vérification (s)",
        ["Start with Windows and shortcuts are available once NAS Monitor is installed."] = "Le démarrage avec Windows et les raccourcis sont disponibles une fois NAS Monitor installé.",
        ["Test connection"] = "Tester la connexion",
        ["Enter the IP address of the NAS first."] = "Saisissez d'abord l'adresse IP du NAS.",
        ["Unable to detect the MAC address of {0}.\n\nCheck that the NAS is on and on the same network. Otherwise, read it in DSM (Control Panel > Info Center > Network) or on the label of the NAS."] = "Impossible de détecter l'adresse MAC de {0}.\n\nVérifiez que le NAS est allumé et sur le même réseau. Sinon, lisez-la dans DSM (Panneau de configuration > Centre d'infos > Réseau) ou sur l'étiquette du NAS.",
        ["The NAS {0} answers the ping."] = "Le NAS {0} répond au ping.",
        ["The NAS {0} does not answer the ping."] = "Le NAS {0} ne répond pas au ping.",
        ["The check interval must be a whole number of at least {0} seconds."] = "L'intervalle de vérification doit être un nombre entier d'au moins {0} secondes.",
        ["The DSM port must be a number between 1 and 65535."] = "Le port DSM doit être un nombre entre 1 et 65535.",
        ["Invalid MAC address: 12 hexadecimal digits are expected (for example 00:11:32:AA:BB:CC)."] = "Adresse MAC invalide : 12 chiffres hexadécimaux sont attendus (par exemple 00:11:32:AA:BB:CC).",
        ["Two-factor authentication required"] = "Double authentification requise",
        ["Enter the code generated by your authenticator app:"] = "Saisissez le code généré par votre application d'authentification :",
        ["Confirm"] = "Valider",

        // À propos, nouveautés, mise à jour
        ["Version {0}"] = "Version {0}",
        ["Files"] = "Fichiers",
        ["Log"] = "Journal",
        ["Third-party components"] = "Composants tiers",
        ["No change is listed."] = "Aucun changement n'est indiqué.",
        ["Version {0} - {1}"] = "Version {0} - {1}",
        ["Installed version: {0}"] = "Version installée : {0}",
        ["Install now"] = "Installer maintenant",
        ["Skip this version"] = "Ignorer cette version",
        ["The update failed, nothing was changed:\n{0}"] = "La mise à jour a échoué, rien n'a été modifié :\n{0}",

        // NAS et DSM
        ["A two-factor authentication code is required."] = "Un code de double authentification est requis.",
        ["The NAS refused to shut down because one or more virtual machines are running in Virtual Machine Manager. Stop them, then try again."] = "Le NAS a refusé l'extinction car une ou plusieurs machines virtuelles sont en marche dans Virtual Machine Manager. Arrêtez-les, puis réessayez.",
        ["Cannot reach the NAS (DSM):\n{0}"] = "Impossible de contacter le NAS (DSM) :\n{0}",
        ["Error while sending the shutdown command:\n{0}"] = "Erreur lors de l'envoi de la commande d'extinction :\n{0}",
        ["Cannot read the disk usage from DSM."] = "Impossible de lire l'occupation des disques dans DSM.",
        ["DSM sign-in failed (code {0}): {1}"] = "Connexion à DSM refusée (code {0}) : {1}",
        ["Wrong user name or password."] = "Identifiant ou mot de passe incorrect.",
        ["This account is disabled."] = "Ce compte est désactivé.",
        ["This account does not have the required permission."] = "Ce compte n'a pas la permission nécessaire.",
        ["This computer's IP address is blocked by the NAS (too many attempts?)."] = "L'adresse IP de cet ordinateur est bloquée par le NAS (trop de tentatives ?).",
        ["The password of this account has expired, change it on the NAS."] = "Le mot de passe de ce compte a expiré, changez-le sur le NAS.",
        ["The NAS requires a password change for this account."] = "Le NAS exige un changement de mot de passe pour ce compte.",
        ["This account is locked (too many failed sign-in attempts)."] = "Ce compte est verrouillé (trop de tentatives de connexion échouées).",
        ["Unknown error."] = "Erreur inconnue.",
        ["The NAS refused the shutdown command. Details are in the log."] = "Le NAS a refusé la commande d'extinction. Le détail est dans le journal.",
        ["The MAC address is not valid."] = "L'adresse MAC n'est pas valide.",

        // Mise à jour de l'outil
        ["The SHA-256 checksum of the update is unreadable."] = "L'empreinte SHA-256 de la mise à jour est illisible.",
        ["The downloaded file does not match its SHA-256 checksum, it was deleted."] = "Le fichier téléchargé ne correspond pas à son empreinte SHA-256, il a été supprimé.",

        // Lanceur
        ["Cannot start:\n\n{0}"] = "Démarrage impossible :\n\n{0}",
        ["Application not found:\n{0}"] = "Application introuvable :\n{0}",
        ["Cannot write {0} to the folder:\n{1}\n\n{2}"] = "Impossible d'écrire {0} dans le dossier :\n{1}\n\n{2}",
        ["The {0} is required. Download and install it now?"] = "Le {0} est nécessaire. Le télécharger et l'installer maintenant ?",
        ["{0} cannot start without the {1}."] = "{0} ne peut pas démarrer sans le {1}.",
        ["Download of the {0} failed:\n\n{1}"] = "Téléchargement du {0} impossible :\n\n{1}",
        ["Installation of the {0} cancelled:\n\n{1}"] = "Installation du {0} annulée :\n\n{1}",
        ["The {0} was not installed (code {1})."] = "Le {0} n'a pas été installé (code {1}).",
        ["Download interrupted."] = "Téléchargement interrompu.",
        ["Downloading the {0}…"] = "Téléchargement du {0}…",
        ["Download cancelled."] = "Téléchargement annulé.",
    };
}
