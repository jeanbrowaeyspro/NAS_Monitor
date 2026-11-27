#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
NAS Monitor - Surveillance et controle d'un NAS Synology depuis le systray Windows.

Fonctionnalites :
- Icone dans le systray indiquant si le NAS est en ligne (vert) ou hors ligne (rouge)
- Clic sur l'icone -> menu avec : Statut, Allumer (Wake-on-LAN), Eteindre (API DSM), Parametres, Quitter
- Fenetre de parametres pour saisir/modifier IP, adresse MAC, port DSM, identifiants DSM
- Stockage des informations de connexion dans un fichier chiffre (nas_config.enc) a cote du script
- Option de demarrage automatique avec Windows (case a cocher dans les parametres)

Dependances (a installer avec pip) :
    pip install pystray pillow cryptography requests pywin32

Le module winreg est fourni nativement avec Python sous Windows (pas besoin de l'installer).
"""

import os
import sys
import json
import socket
import struct
import threading
import time
import base64
import subprocess
import ipaddress
import re

import tkinter as tk
from tkinter import ttk, messagebox

try:
    import requests
    requests.packages.urllib3.disable_warnings()
except ImportError:
    requests = None

from cryptography.fernet import Fernet, InvalidToken
from cryptography.hazmat.primitives import hashes
from cryptography.hazmat.primitives.kdf.pbkdf2 import PBKDF2HMAC

import pystray
from PIL import Image, ImageDraw

# ----------------------------------------------------------------------------
# Configuration generale
# ----------------------------------------------------------------------------

APP_NAME = "NAS Monitor"


def app_dir():
    """Retourne le dossier ou se trouve l'executable / le script (pour stocker la config a cote)."""
    if getattr(sys, "frozen", False):
        return os.path.dirname(sys.executable)
    return os.path.dirname(os.path.abspath(__file__))


LOG_PATH = os.path.join(app_dir(), "nas_monitor.log")


def log_event(message: str) -> None:
    try:
        timestamp = time.strftime("%Y-%m-%d %H:%M:%S")
        with open(LOG_PATH, "a", encoding="utf-8") as f:
            f.write(f"[{timestamp}] {message}\n")
    except Exception:
        pass


def clear_log() -> None:
    try:
        with open(LOG_PATH, "w", encoding="utf-8") as f:
            f.write("")
    except Exception:
        pass


CONFIG_PATH = os.path.join(app_dir(), "nas_config.enc")

# Cle "applicative" fixe utilisee pour chiffrer/dechiffrer automatiquement le fichier
# de config sans demander de mot de passe a l'utilisateur. Cela protege le fichier
# d'une simple lecture (notepad, copie sur une cle USB, etc.) mais pas d'une personne
# qui aurait acces au code source de ce programme.
_APP_SECRET = b"NasMonitor-DS225plus-static-app-key-v1"

def _derive_key(secret: bytes) -> bytes:
    kdf = PBKDF2HMAC(
        algorithm=hashes.SHA256(),
        length=32,
        salt=b"nas-monitor-fixed-salt-2024",
        iterations=200_000,
    )
    return base64.urlsafe_b64encode(kdf.derive(secret))

_FERNET = Fernet(_derive_key(_APP_SECRET))

DEFAULT_CONFIG = {
    "nas_ip": "",
    "nas_mac": "",
    "dsm_port": "5001",
    "dsm_use_https": True,
    "dsm_user": "",
    "dsm_password": "",
    "dsm_device_id": "",
    "ping_interval": 15,        # secondes
    "start_with_windows": False,
}


def load_config() -> dict:
    if not os.path.exists(CONFIG_PATH):
        return dict(DEFAULT_CONFIG)
    try:
        with open(CONFIG_PATH, "rb") as f:
            encrypted = f.read()
        decrypted = _FERNET.decrypt(encrypted)
        data = json.loads(decrypted.decode("utf-8"))
        cfg = dict(DEFAULT_CONFIG)
        cfg.update(data)
        return cfg
    except (InvalidToken, json.JSONDecodeError, OSError):
        # Fichier corrompu ou illisible : on repart sur une config vide
        return dict(DEFAULT_CONFIG)


def save_config(cfg: dict) -> None:
    data = json.dumps(cfg).encode("utf-8")
    encrypted = _FERNET.encrypt(data)
    with open(CONFIG_PATH, "wb") as f:
        f.write(encrypted)


# ----------------------------------------------------------------------------
# Demarrage automatique avec Windows (registre HKCU)
# ----------------------------------------------------------------------------

RUN_KEY_PATH = r"Software\Microsoft\Windows\CurrentVersion\Run"
RUN_VALUE_NAME = "NASMonitor"


def set_startup(enabled: bool) -> None:
    if os.name != "nt":
        return
    import winreg
    try:
        key = winreg.OpenKey(winreg.HKEY_CURRENT_USER, RUN_KEY_PATH, 0, winreg.KEY_ALL_ACCESS)
    except OSError:
        return
    try:
        if enabled:
            if getattr(sys, "frozen", False):
                target = f'"{sys.executable}"'
            else:
                target = f'"{sys.executable}" "{os.path.abspath(__file__)}"'
            winreg.SetValueEx(key, RUN_VALUE_NAME, 0, winreg.REG_SZ, target)
        else:
            try:
                winreg.DeleteValue(key, RUN_VALUE_NAME)
            except FileNotFoundError:
                pass
    finally:
        winreg.CloseKey(key)


# ----------------------------------------------------------------------------
# Reseau : ping, Wake-on-LAN, API DSM (extinction)
# ----------------------------------------------------------------------------

def is_online(ip: str, timeout_ms: int = 1000) -> bool:
    if not ip:
        return False
    try:
        if os.name == "nt":
            cmd = ["ping", "-n", "1", "-w", str(timeout_ms), ip]
            flags = subprocess.CREATE_NO_WINDOW
            result = subprocess.run(
                cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                creationflags=flags
            )
        else:
            cmd = ["ping", "-c", "1", "-W", str(max(1, timeout_ms // 1000)), ip]
            result = subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        return result.returncode == 0
    except Exception:
        return False


def get_mac_from_ip(ip: str) -> str:
    """
    Tente de recuperer l'adresse MAC associee a une IP via la table ARP de Windows.
    Necessite que le NAS soit actuellement allume (ou ait communique recemment sur le
    reseau) pour que son entree existe dans le cache ARP. On envoie d'abord un ping
    pour rafraichir/creer cette entree avant de lire la table.
    Retourne une chaine vide si la MAC n'a pas pu etre trouvee.
    """
    if not ip:
        return ""
    try:
        # On ping d'abord pour forcer la creation/mise a jour de l'entree ARP
        is_online(ip, timeout_ms=800)

        if os.name == "nt":
            result = subprocess.run(
                ["arp", "-a", ip],
                stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                creationflags=subprocess.CREATE_NO_WINDOW, text=True
            )
        else:
            result = subprocess.run(
                ["arp", "-n", ip],
                stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True
            )
        output = result.stdout

        import re
        # Formats possibles : "00-11-22-33-44-55" (Windows) ou "00:11:22:33:44:55" (Linux)
        match = re.search(r"([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}", output)
        if match:
            return match.group(0).upper().replace("-", ":")
        return ""
    except Exception as e:
        print(f"Erreur detection MAC : {e}")
        return ""


def _local_broadcast_addresses():
    """
    Recupere les adresses de broadcast des interfaces Windows.
    WakeMeOnLan fonctionne souvent mieux car il cible le broadcast du LAN
    (ex: 192.168.1.255) en plus du broadcast global 255.255.255.255.
    """
    broadcasts = {"255.255.255.255"}
    if os.name != "nt":
        return broadcasts

    try:
        result = subprocess.run(
            ["ipconfig"],
            stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL,
            creationflags=subprocess.CREATE_NO_WINDOW,
            text=True,
            encoding="cp850",
            errors="ignore",
        )
    except Exception:
        return broadcasts

    blocks = re.split(r"\r?\n\s*\r?\n", result.stdout)
    ip_pattern = re.compile(r"(\d{1,3}(?:\.\d{1,3}){3})")

    for block in blocks:
        ipv4_addresses = []
        masks = []
        for line in block.splitlines():
            match = ip_pattern.search(line)
            if not match:
                continue
            value = match.group(1)
            if "IPv4" in line and not value.startswith("127."):
                ipv4_addresses.append(value)
            elif "Subnet Mask" in line or "Masque" in line:
                masks.append(value)

        for ipv4, mask in zip(ipv4_addresses, masks):
            try:
                network = ipaddress.IPv4Network(f"{ipv4}/{mask}", strict=False)
                broadcasts.add(str(network.broadcast_address))
            except ValueError:
                pass

    return broadcasts


def send_wol(mac_address: str, broadcast_ip: str = "255.255.255.255", port: int = 9) -> bool:
    """
    Envoie un paquet Wake-on-LAN.
    Le NAS eteint n'a souvent plus d'IP joignable : le reveil se fait donc par
    adresse MAC, incluse dans le magic packet, envoye en broadcast sur le LAN.
    """
    try:
        mac_clean = mac_address.replace(":", "").replace("-", "").strip().upper()
        if len(mac_clean) != 12:
            raise ValueError("Adresse MAC invalide")
        mac_bytes = bytes.fromhex(mac_clean)
        magic_packet = b"\xff" * 6 + mac_bytes * 16

        broadcasts = _local_broadcast_addresses()
        broadcasts.add(broadcast_ip)
        ports = {port, 7, 9}
        targets = {(address, wol_port) for address in broadcasts for wol_port in ports}

        sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
        try:
            sent = False
            for _ in range(3):
                for target in targets:
                    try:
                        sock.sendto(magic_packet, target)
                        sent = True
                    except OSError:
                        pass
                time.sleep(0.2)
            return sent
        finally:
            sock.close()
    except Exception as e:
        print(f"Erreur WOL : {e}")
        return False


class DSMError(Exception):
    pass


class OTPRequired(DSMError):
    """Levee quand le NAS exige un code de double authentification."""
    pass


DSM_AUTH_ERROR_MESSAGES = {
    400: "Identifiant ou mot de passe incorrect.",
    401: "Ce compte est desactive.",
    402: "Ce compte n'a pas la permission necessaire.",
    407: "L'adresse IP de cet ordinateur est bloquee par le NAS (trop de tentatives ?).",
    408: "Le mot de passe de ce compte a expire, il faut le changer sur le NAS.",
    409: "Le NAS exige un changement de mot de passe pour ce compte.",
    410: "Ce compte est verrouille (trop de tentatives de connexion echouees).",
}

OTP_ERROR_CODES = {403, 404, 406}


def _dsm_error_message(code) -> str:
    return DSM_AUTH_ERROR_MESSAGES.get(code, "Erreur inconnue.")


def dsm_login(cfg: dict, otp_code: str = None):
    """
    Se connecte a l'API DSM. Gere la double authentification (2FA) :
    - Si un device_id (token d'appareil de confiance) est deja enregistre dans la config,
      il est envoye et permet de sauter completement la saisie du code OTP.
    - Sinon, si le NAS exige un code OTP, leve OTPRequired (l'appelant doit alors redemander
      en fournissant otp_code).
    - En cas de succes avec un nouveau device_id retourne par le NAS, celui-ci est renvoye
      pour etre sauvegarde par l'appelant (a usage unique a chaque "premiere" connexion).

    Retourne (sid, nouveau_device_id_ou_None).
    """
    if requests is None:
        raise DSMError("Le module 'requests' n'est pas installe (pip install requests).")

    ip = cfg.get("nas_ip", "")
    port = cfg.get("dsm_port", "5001")
    user = cfg.get("dsm_user", "")
    password = cfg.get("dsm_password", "")
    scheme = "https" if cfg.get("dsm_use_https", True) else "http"
    device_id = cfg.get("dsm_device_id", "")

    if not ip or not user or not password:
        raise DSMError("IP, identifiant ou mot de passe DSM manquant dans les parametres.")

    login_url = f"{scheme}://{ip}:{port}/webapi/auth.cgi"
    login_params = {
        "api": "SYNO.API.Auth",
        "version": "7",
        "method": "login",
        "account": user,
        "passwd": password,
        "session": "NASMonitor",
        "format": "sid",
        "enable_device_token": "yes",
        "enable_syno_token": "yes",
    }
    if device_id:
        login_params["device_id"] = device_id
    if otp_code:
        login_params["otp_code"] = otp_code

    try:
        resp = requests.get(login_url, params=login_params, verify=False, timeout=10)
        data = resp.json()
    except Exception as e:
        raise DSMError(f"Impossible de contacter le NAS (DSM) : {e}")

    if not data.get("success"):
        code = data.get("error", {}).get("code")
        if code in OTP_ERROR_CODES:
            raise OTPRequired("Code de double authentification requis.")
        log_event(f"Echec authentification DSM. Reponse complete : {data}")
        raise DSMError(f"Authentification DSM echouee (code {code}) : {_dsm_error_message(code)}")

    sid = data["data"]["sid"]
    syno_token = data["data"].get("synotoken", "")
    new_device_id = data["data"].get("did") or data["data"].get("device_id")
    log_event(f"Connexion DSM reussie. sid present: {bool(sid)}, "
              f"syno_token present: {bool(syno_token)}, device_id present: {bool(new_device_id)}")
    return sid, syno_token, new_device_id


def dsm_shutdown(cfg: dict, otp_provider=None) -> None:
    """
    Se connecte a l'API DSM du NAS et envoie la commande d'extinction.
    Si la 2FA est active et qu'aucun device_id de confiance n'est encore enregistre,
    otp_provider() est appelee pour demander le code a l'utilisateur (doit retourner
    une chaine ou None si annule).
    """
    try:
        sid, syno_token, new_device_id = dsm_login(cfg)
    except OTPRequired:
        if otp_provider is None:
            raise
        otp_code = otp_provider()
        if not otp_code:
            raise DSMError("Code de double authentification non fourni, operation annulee.")
        sid, syno_token, new_device_id = dsm_login(cfg, otp_code=otp_code)

    if new_device_id and new_device_id != cfg.get("dsm_device_id"):
        cfg["dsm_device_id"] = new_device_id
        save_config(cfg)

    ip = cfg.get("nas_ip", "")
    port = cfg.get("dsm_port", "5001")
    scheme = "https" if cfg.get("dsm_use_https", True) else "http"
    base_url = f"{scheme}://{ip}:{port}/webapi"

    success, raw_data = _try_dsm_shutdown_request(base_url, sid, syno_token)
    if success:
        return

    running_vm_ids = raw_data.get("error", {}).get("errors", {}).get("runningTasks", [])
    blocked_by_vm = any("vm_running" in task for task in running_vm_ids)

    log_event(f"Echec extinction. Reponse complete : {raw_data}")

    if blocked_by_vm:
        raise DSMError(
            "Le NAS a refuse l'extinction car une ou plusieurs machines virtuelles sont en cours "
            "d'execution dans Virtual Machine Manager. Arrete-les manuellement puis reessaie."
        )

    raise DSMError(
        "Le NAS a refuse la commande d'extinction. "
        "Detail complet enregistre dans nas_monitor.log (a cote du programme)."
    )


def _try_dsm_shutdown_request(base_url: str, sid: str, syno_token: str):
    """Envoie la requete d'extinction. Retourne (succes: bool, reponse_json: dict)."""
    shutdown_params = {
        "api": "SYNO.Core.System",
        "version": "1",
        "method": "shutdown",
        "_sid": sid,
    }
    if syno_token:
        shutdown_params["SynoToken"] = syno_token
    try:
        resp = requests.get(
            f"{base_url}/entry.cgi", params=shutdown_params, verify=False, timeout=10,
            headers={"X-SYNO-TOKEN": syno_token} if syno_token else None,
        )
        data = resp.json()
    except Exception as e:
        raise DSMError(f"Erreur lors de l'envoi de la commande d'extinction : {e}")
    return bool(data.get("success")), data


def _size_to_int(value):
    try:
        return int(value)
    except (TypeError, ValueError):
        return None


def _volume_name(volume: dict) -> str:
    for key in ("display_name", "name", "volume_id", "id", "volume_path", "path"):
        value = volume.get(key)
        if value:
            return str(value)
    return "Volume"


def _volume_usage_from_dict(volume: dict):
    total = None
    used = None

    size_info = volume.get("size")
    if isinstance(size_info, dict):
        total = _size_to_int(size_info.get("total") or size_info.get("total_size"))
        used = _size_to_int(size_info.get("used") or size_info.get("used_size"))

    if total is None:
        for key in ("total_size", "total", "size_total", "vol_size_total", "capacity", "total_byte"):
            total = _size_to_int(volume.get(key))
            if total:
                break

    if used is None:
        for key in ("used_size", "used", "size_used", "vol_size_used", "used_byte"):
            used = _size_to_int(volume.get(key))
            if used is not None:
                break

    if not total or used is None:
        return None

    if _volume_name(volume) != "Volume":
        return None

    percent = max(0, min(100, round((used / total) * 100)))
    if percent >= 100:
        return None

    #return f"{_volume_name(volume)} {percent}%"
    return f"{percent}%"


def _extract_volume_usage(data):
    usages = []

    def walk(value):
        if isinstance(value, dict):
            usage = _volume_usage_from_dict(value)
            if usage and usage not in usages:
                usages.append(usage)
            for child in value.values():
                walk(child)
        elif isinstance(value, list):
            for child in value:
                walk(child)

    walk(data)
    return usages


def dsm_disk_usage_lines(cfg: dict):
    """
    Lit l'occupation des volumes via l'API DSM.
    Plusieurs variantes sont tentees car Synology expose ces donnees avec des noms
    d'API legerement differents selon les versions DSM.
    """
    if requests is None:
        raise DSMError("Le module 'requests' n'est pas installe (pip install requests).")

    sid, syno_token, new_device_id = dsm_login(cfg)
    if new_device_id and new_device_id != cfg.get("dsm_device_id"):
        cfg["dsm_device_id"] = new_device_id
        save_config(cfg)

    ip = cfg.get("nas_ip", "")
    port = cfg.get("dsm_port", "5001")
    scheme = "https" if cfg.get("dsm_use_https", True) else "http"
    base_url = f"{scheme}://{ip}:{port}/webapi/entry.cgi"

    attempts = (
        ("SYNO.Core.Storage.Volume", "1", "list", {}),
        ("SYNO.Storage.CGI.Storage", "1", "load_info", {}),
        ("SYNO.Storage.CGI.Storage", "1", "load_info", {"query": "volume"}),
        ("SYNO.Storage.CGI.Storage", "1", "load_info", {"type": "volume"}),
    )

    for api, version, method, extra_params in attempts:
        params = {
            "api": api,
            "version": version,
            "method": method,
            "_sid": sid,
        }
        params.update(extra_params)
        try:
            resp = requests.get(
                base_url,
                params=params,
                verify=False,
                timeout=10,
                headers={"X-SYNO-TOKEN": syno_token} if syno_token else None,
            )
            data = resp.json()
        except Exception as e:
            log_event(f"Echec lecture disques DSM ({api}.{method}) : {e}")
            continue

        if not data.get("success"):
            log_event(f"Echec lecture disques DSM ({api}.{method}). Reponse : {data}")
            continue

        usages = _extract_volume_usage(data.get("data", data))
        if usages:
            return usages

    raise DSMError("Impossible de lire l'occupation des disques via DSM.")


# ----------------------------------------------------------------------------
# Icones du systray (generees dynamiquement, pas de fichier image necessaire)
# ----------------------------------------------------------------------------

def ask_otp_code_blocking() -> str:
    """
    Ouvre une petite fenetre demandant le code de double authentification (OTP) et
    bloque jusqu'a ce que l'utilisateur valide ou annule. Retourne le code saisi,
    ou une chaine vide si annule. Concu pour etre appele depuis un thread d'arriere-plan
    (cree son propre root Tk independant de la fenetre principale).
    """
    result = {"code": ""}
    root = tk.Tk()
    root.title(APP_NAME)
    root.resizable(False, False)
    root.attributes("-topmost", True)

    frame = ttk.Frame(root, padding=15)
    frame.pack()

    ttk.Label(frame, text="Double authentification requise",
              font=("Segoe UI", 10, "bold")).pack(pady=(0, 5))
    ttk.Label(frame, text="Saisis le code genere par ton application\n"
                          "d'authentification (Google Authenticator, etc.) :").pack(pady=(0, 10))

    code_var = tk.StringVar()
    entry = ttk.Entry(frame, textvariable=code_var, width=15, justify="center",
                       font=("Segoe UI", 14))
    entry.pack(pady=(0, 10))
    entry.focus_set()

    def validate():
        result["code"] = code_var.get().strip()
        root.destroy()

    def cancel():
        result["code"] = ""
        root.destroy()

    btn_frame = ttk.Frame(frame)
    btn_frame.pack()
    ttk.Button(btn_frame, text="Valider", command=validate).pack(side="left", padx=5)
    ttk.Button(btn_frame, text="Annuler", command=cancel).pack(side="left", padx=5)

    root.bind("<Return>", lambda e: validate())
    root.protocol("WM_DELETE_WINDOW", cancel)

    root.mainloop()
    return result["code"]


def make_icon_image(color) -> Image.Image:
    """
    Genere une icone simple et lisible meme en tres petite taille (16x16 dans le tray) :
    toute la forme est remplie avec la couleur de statut, sans contour qui mangerait
    l'espace une fois reduite.
    """
    size = 64
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    margin = 2
    draw.rounded_rectangle(
        (margin, margin, size - margin, size - margin),
        radius=12,
        fill=color,
    )
    return img


ICON_ONLINE = make_icon_image((40, 200, 80, 255))
ICON_OFFLINE = make_icon_image((210, 50, 50, 255))
ICON_UNKNOWN = make_icon_image((180, 180, 180, 255))


# ----------------------------------------------------------------------------
# Fenetre de parametres (Tkinter)
# ----------------------------------------------------------------------------

class SettingsWindow:
    def __init__(self, cfg: dict, on_save):
        self.cfg = cfg
        self.on_save = on_save
        self.root = tk.Tk()
        self.root.title(f"{APP_NAME} - Parametres")
        self.root.resizable(False, False)
        self._build_ui()
        self.root.protocol("WM_DELETE_WINDOW", self.root.destroy)

    def _build_ui(self):
        pad = {"padx": 10, "pady": 5}
        frame = ttk.Frame(self.root)
        frame.pack(padx=10, pady=10)

        row = 0
        ttk.Label(frame, text="Connexion au NAS", font=("Segoe UI", 10, "bold")).grid(
            row=row, column=0, columnspan=2, sticky="w", pady=(0, 8))
        row += 1

        ttk.Label(frame, text="Adresse IP du NAS :").grid(row=row, column=0, sticky="e", **pad)
        self.ip_var = tk.StringVar(value=self.cfg.get("nas_ip", ""))
        ttk.Entry(frame, textvariable=self.ip_var, width=30).grid(row=row, column=1, **pad)
        row += 1

        ttk.Label(frame, text="Adresse MAC (pour WOL) :").grid(row=row, column=0, sticky="e", **pad)
        mac_frame = ttk.Frame(frame)
        mac_frame.grid(row=row, column=1, sticky="w", padx=10, pady=5)
        self.mac_var = tk.StringVar(value=self.cfg.get("nas_mac", ""))
        ttk.Entry(mac_frame, textvariable=self.mac_var, width=20).pack(side="left")
        ttk.Button(mac_frame, text="Detecter", command=self._detect_mac).pack(side="left", padx=(5, 0))
        row += 1

        ttk.Label(frame, text="Le NAS doit etre allume pour que la detection fonctionne",
                  foreground="gray").grid(row=row, column=1, sticky="w", padx=10)
        row += 1

        ttk.Separator(frame, orient="horizontal").grid(row=row, column=0, columnspan=2, sticky="ew", pady=8)
        row += 1

        ttk.Label(frame, text="API DSM (pour eteindre le NAS)", font=("Segoe UI", 10, "bold")).grid(
            row=row, column=0, columnspan=2, sticky="w", pady=(0, 8))
        row += 1

        ttk.Label(frame, text="Port DSM :").grid(row=row, column=0, sticky="e", **pad)
        self.port_var = tk.StringVar(value=str(self.cfg.get("dsm_port", "5001")))
        ttk.Entry(frame, textvariable=self.port_var, width=30).grid(row=row, column=1, **pad)
        row += 1

        self.https_var = tk.BooleanVar(value=self.cfg.get("dsm_use_https", True))
        ttk.Checkbutton(frame, text="Utiliser HTTPS", variable=self.https_var).grid(
            row=row, column=1, sticky="w", padx=10)
        row += 1

        ttk.Label(frame, text="Identifiant DSM :").grid(row=row, column=0, sticky="e", **pad)
        self.user_var = tk.StringVar(value=self.cfg.get("dsm_user", ""))
        ttk.Entry(frame, textvariable=self.user_var, width=30).grid(row=row, column=1, **pad)
        row += 1

        ttk.Label(frame, text="Mot de passe DSM :").grid(row=row, column=0, sticky="e", **pad)
        self.pwd_var = tk.StringVar(value=self.cfg.get("dsm_password", ""))
        pwd_entry = ttk.Entry(frame, textvariable=self.pwd_var, width=30, show="*")
        pwd_entry.grid(row=row, column=1, **pad)
        row += 1

        self.show_pwd_var = tk.BooleanVar(value=False)
        def toggle_pwd():
            pwd_entry.config(show="" if self.show_pwd_var.get() else "*")
        ttk.Checkbutton(frame, text="Afficher le mot de passe", variable=self.show_pwd_var,
                         command=toggle_pwd).grid(row=row, column=1, sticky="w", padx=10)
        row += 1

        ttk.Label(frame, text="Conseil : cree un compte DSM dedie avec des droits limites",
                  foreground="gray").grid(row=row, column=0, columnspan=2, sticky="w", padx=10)
        row += 1

        ttk.Separator(frame, orient="horizontal").grid(row=row, column=0, columnspan=2, sticky="ew", pady=8)
        row += 1

        ttk.Label(frame, text="Divers", font=("Segoe UI", 10, "bold")).grid(
            row=row, column=0, columnspan=2, sticky="w", pady=(0, 8))
        row += 1

        ttk.Label(frame, text="Intervalle de verification (s) :").grid(row=row, column=0, sticky="e", **pad)
        self.interval_var = tk.StringVar(value=str(self.cfg.get("ping_interval", 15)))
        ttk.Entry(frame, textvariable=self.interval_var, width=30).grid(row=row, column=1, **pad)
        row += 1

        self.startup_var = tk.BooleanVar(value=self.cfg.get("start_with_windows", False))
        ttk.Checkbutton(frame, text="Demarrer automatiquement avec Windows",
                         variable=self.startup_var).grid(row=row, column=0, columnspan=2, sticky="w", padx=10)
        row += 1

        ttk.Separator(frame, orient="horizontal").grid(row=row, column=0, columnspan=2, sticky="ew", pady=8)
        row += 1

        btn_frame = ttk.Frame(frame)
        btn_frame.grid(row=row, column=0, columnspan=2, pady=(5, 0))
        ttk.Button(btn_frame, text="Tester la connexion", command=self._test_connection).pack(side="left", padx=5)
        ttk.Button(btn_frame, text="Enregistrer", command=self._save).pack(side="left", padx=5)
        ttk.Button(btn_frame, text="Annuler", command=self.root.destroy).pack(side="left", padx=5)

    def _detect_mac(self):
        ip = self.ip_var.get().strip()
        if not ip:
            messagebox.showwarning(APP_NAME, "Renseigne d'abord une adresse IP.")
            return
        self.root.config(cursor="wait")
        self.root.update()
        mac = get_mac_from_ip(ip)
        self.root.config(cursor="")
        if mac:
            self.mac_var.set(mac)
            messagebox.showinfo(APP_NAME, f"Adresse MAC detectee : {mac}")
        else:
            messagebox.showwarning(
                APP_NAME,
                "Impossible de detecter la MAC.\n\n"
                "Verifie que le NAS est actuellement allume et joignable sur le reseau, "
                "puis reessaie. Si le probleme persiste, tu peux la trouver sur le NAS dans "
                "Panneau de configuration > Info Centre, ou sur l'etiquette sous l'appareil."
            )

    def _test_connection(self):
        ip = self.ip_var.get().strip()
        if not ip:
            messagebox.showwarning(APP_NAME, "Renseigne d'abord une adresse IP.")
            return
        online = is_online(ip)
        if online:
            messagebox.showinfo(APP_NAME, f"Le NAS ({ip}) repond au ping. Il est en ligne.")
        else:
            messagebox.showwarning(APP_NAME, f"Le NAS ({ip}) ne repond pas au ping. "
                                               f"Il est peut-etre eteint ou l'IP est incorrecte.")

    def _save(self):
        try:
            interval = int(self.interval_var.get())
            if interval < 5:
                raise ValueError
        except ValueError:
            messagebox.showerror(APP_NAME, "L'intervalle doit etre un nombre entier (>= 5 secondes).")
            return

        mac = self.mac_var.get().strip()
        if mac:
            mac_clean = mac.replace(":", "").replace("-", "")
            if len(mac_clean) != 12:
                messagebox.showerror(APP_NAME, "L'adresse MAC saisie n'est pas valide.")
                return

        new_cfg = {
            "nas_ip": self.ip_var.get().strip(),
            "nas_mac": mac,
            "dsm_port": self.port_var.get().strip() or "5001",
            "dsm_use_https": self.https_var.get(),
            "dsm_user": self.user_var.get().strip(),
            "dsm_password": self.pwd_var.get(),
            "dsm_device_id": self.cfg.get("dsm_device_id", ""),
            "ping_interval": interval,
            "start_with_windows": self.startup_var.get(),
        }

        save_config(new_cfg)
        set_startup(new_cfg["start_with_windows"])
        self.on_save(new_cfg)
        messagebox.showinfo(APP_NAME, "Parametres enregistres.")
        self.root.destroy()

    def show(self):
        self.root.mainloop()


# ----------------------------------------------------------------------------
# Application principale (systray)
# ----------------------------------------------------------------------------

class NasMonitorApp:
    def __init__(self):
        self.cfg = load_config()
        self.status_online = None  # None = inconnu, True/False ensuite
        self.pending_status = None
        self.pending_status_count = 0
        self.disk_usage_lines = []
        self.last_disk_usage_check = 0
        self.lock = threading.Lock()
        self.icon = pystray.Icon(
            APP_NAME,
            icon=ICON_UNKNOWN,
            title=self._title_text(),
            menu=self._build_menu(),
        )
        self.stop_event = threading.Event()

    # --- Texte / icone selon le statut -------------------------------------

    def _title_text(self) -> str:
        ip = self.cfg.get("nas_ip") or "non configure"
        if self.status_online is None:
            etat = "verification..."
        elif self.status_online:
            etat = "en ligne"
        else:
            etat = "hors ligne"
        lines = [APP_NAME, f"{ip} : {etat}"]
        if self.status_online and self.disk_usage_lines:
            lines.append("Occupation disques : " + ", ".join(self.disk_usage_lines))
        return "\n".join(lines)

    def _current_icon_image(self):
        if self.status_online is None:
            return ICON_UNKNOWN
        return ICON_ONLINE if self.status_online else ICON_OFFLINE

    def _refresh_icon(self):
        self.icon.icon = self._current_icon_image()
        self.icon.title = self._title_text()
        self.icon.menu = self._build_menu()

    # --- Construction du menu contextuel ------------------------------------

    def _build_menu(self):
        if self.status_online is None:
            statut_label = "Statut : verification..."
        elif self.status_online:
            statut_label = "Statut : EN LIGNE"
        else:
            statut_label = "Statut : HORS LIGNE"

        return pystray.Menu(
            pystray.MenuItem(statut_label, None, enabled=False),
            pystray.MenuItem("Verifier maintenant", self._on_check_now),
            pystray.Menu.SEPARATOR,
            pystray.MenuItem("Allumer", self._on_wake),
            pystray.MenuItem("Eteindre", self._on_shutdown),
            pystray.Menu.SEPARATOR,
            pystray.MenuItem("Parametres", self._on_settings),
            pystray.MenuItem("Quitter", self._on_quit),
        )

    # --- Actions du menu -----------------------------------------------------

    def _on_check_now(self, icon=None, item=None):
        threading.Thread(target=self._check_once, daemon=True).start()

    def _on_wake(self, icon=None, item=None):
        mac = self.cfg.get("nas_mac", "")
        if not mac:
            self._notify("MAC inconnue, tentative de detection automatique...")
            ip = self.cfg.get("nas_ip", "")
            mac = get_mac_from_ip(ip)
            if mac:
                with self.lock:
                    self.cfg["nas_mac"] = mac
                    save_config(self.cfg)
                self._notify(f"Adresse MAC detectee et enregistree : {mac}")
            else:
                self._notify(
                    "Impossible de detecter la MAC automatiquement (le NAS doit etre allume "
                    "au moins une fois pour cela). Renseigne-la manuellement dans Parametres."
                )
                return
        ok = send_wol(mac)
        if ok:
            self._notify("Paquet Wake-on-LAN envoye au NAS.")
        else:
            self._notify("Echec de l'envoi du paquet Wake-on-LAN (adresse MAC invalide ?).")

    def _on_shutdown(self, icon=None, item=None):
        def do_shutdown():
            try:
                self._notify("Extinction en cours...", short="Extinction en cours...")
                dsm_shutdown(self.cfg, otp_provider=ask_otp_code_blocking)
                self._notify("Commande d'extinction envoyee au NAS.")
            except DSMError as e:
                self._notify(
                    f"Erreur extinction : {e}",
                    short=str(e) if "machine" in str(e) else
                          "Erreur lors de l'extinction. Detail dans nas_monitor.log.",
                )
        threading.Thread(target=do_shutdown, daemon=True).start()

    def _on_settings(self, icon=None, item=None):
        def open_window():
            win = SettingsWindow(self.cfg, on_save=self._on_settings_saved)
            win.show()
        threading.Thread(target=open_window, daemon=True).start()

    def _on_settings_saved(self, new_cfg: dict):
        with self.lock:
            self.cfg = new_cfg
        self._on_check_now()

    def _on_quit(self, icon=None, item=None):
        self.stop_event.set()
        self.icon.stop()

    # --- Notifications --------------------------------------------------------

    def _notify(self, message: str, short: str = None):
        """
        Enregistre le message complet dans le fichier log (pour diagnostic / a fournir
        en cas de probleme), et affiche une notification courte dans le tray.
        """
        log_event(message)
        try:
            self.icon.notify(short or message, title=APP_NAME)
        except Exception:
            print(message)

    # --- Boucle de verification periodique -------------------------------------

    def _check_once(self):
        ip = self.cfg.get("nas_ip", "")
        ping_ok = is_online(ip, timeout_ms=1800) if ip else False
        with self.lock:
            previous_status = self.status_online
            if self.pending_status == ping_ok:
                self.pending_status_count += 1
            else:
                self.pending_status = ping_ok
                self.pending_status_count = 1

            required_confirmations = 3 if ping_ok else 2
            status_changed = False
            if self.pending_status_count >= required_confirmations and self.status_online != ping_ok:
                self.status_online = ping_ok
                status_changed = previous_status is not None

            online = self.status_online is True
            if self.status_online is False:
                self.disk_usage_lines = []
        self._refresh_icon()

        if status_changed:
            if self.status_online:
                self._notify("NAS detecte en ligne.", short="NAS en ligne.")
            else:
                self._notify("NAS detecte hors ligne.", short="NAS hors ligne.")

        if online:
            self._refresh_disk_usage_if_needed()

        # Si le NAS est en ligne et qu'on n'a pas encore sa MAC, on la detecte
        # et on l'enregistre automatiquement pour pouvoir l'allumer plus tard.
        if online and ip and not self.cfg.get("nas_mac"):
            mac = get_mac_from_ip(ip)
            if mac:
                with self.lock:
                    self.cfg["nas_mac"] = mac
                    save_config(self.cfg)
                self._notify(f"Adresse MAC du NAS detectee automatiquement : {mac}")

    def _refresh_disk_usage_if_needed(self):
        now = time.time()
        with self.lock:
            should_refresh = now - self.last_disk_usage_check >= 60
            if should_refresh:
                self.last_disk_usage_check = now

        if not should_refresh:
            return

        try:
            disk_usage_lines = dsm_disk_usage_lines(self.cfg)
        except DSMError as e:
            log_event(f"Occupation disques indisponible : {e}")
            return

        with self.lock:
            self.disk_usage_lines = disk_usage_lines
        self._refresh_icon()

    def _monitor_loop(self):
        # La toute premiere verification est deja faite dans run() avant le lancement
        # du tray, donc on attend directement le premier intervalle ici.
        while not self.stop_event.is_set():
            interval = max(5, int(self.cfg.get("ping_interval", 15)))
            self.stop_event.wait(interval)
            if self.stop_event.is_set():
                break
            self._check_once()

    def run(self):
        # Si pas encore configure, ouvrir directement la fenetre de parametres
        if not self.cfg.get("nas_ip"):
            self._on_settings()

        # Verification immediate du statut avant meme d'afficher l'icone dans le tray,
        # pour eviter d'afficher "inconnu" (gris) pendant l'attente du premier intervalle.
        self._check_once()

        threading.Thread(target=self._monitor_loop, daemon=True).start()
        self.icon.run()


# ----------------------------------------------------------------------------
# Verrou mono-instance : empeche de lancer deux fois le logiciel en parallele.
# Fonctionne aussi bien en script Python qu'en .exe compile, sans dependance
# supplementaire : on tente simplement de reserver un port local fixe. Si un
# autre processus le detient deja, c'est qu'une instance tourne deja.
# ----------------------------------------------------------------------------

_SINGLE_INSTANCE_PORT = 51877
_instance_lock_socket = None  # garde une reference pour ne pas liberer le port


def acquire_single_instance_lock() -> bool:
    global _instance_lock_socket
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 0)
    try:
        s.bind(("127.0.0.1", _SINGLE_INSTANCE_PORT))
        s.listen(1)
        _instance_lock_socket = s  # conserve la socket ouverte pendant toute la duree de vie de l'app
        return True
    except OSError:
        s.close()
        return False


def show_already_running_popup():
    root = tk.Tk()
    root.withdraw()
    root.attributes("-topmost", True)
    messagebox.showwarning(
        APP_NAME,
        f"{APP_NAME} est deja en cours d'execution.\n\n"
        "Regarde dans la zone de notification (systray) de Windows, "
        "pres de l'horloge en bas a droite.",
    )
    root.destroy()


def main():
    if os.name != "nt":
        print("Attention : ce script est concu pour Windows (systray, demarrage automatique, ping).")

    if not acquire_single_instance_lock():
        show_already_running_popup()
        sys.exit(0)

    clear_log()
    log_event(f"{APP_NAME} demarre.")
    app = NasMonitorApp()
    app.run()


if __name__ == "__main__":
    main()
