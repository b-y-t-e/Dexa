#!/usr/bin/env python3
"""
Publishes the landing page and the installer to every site listed in SITES.

    python publish_site.py                # page + installer of the version in version.txt
    python publish_site.py --page-only    # only index.html

deploy.py runs it after pushing the tag. The installer is taken from the GitHub Release,
so every place serves exactly the same file. FTP access comes from .env (see .env.example).
"""
import argparse
import hashlib
import json
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from dataclasses import dataclass
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).parent
RELEASE_API = "https://api.github.com/repos/b-y-t-e/Dexa/releases/tags/v{version}"
INSTALLER = "Dexa-win-Setup.exe"
GITHUB_INSTALLER_URL = f"https://github.com/b-y-t-e/Dexa/releases/latest/download/{INSTALLER}"
RELEASE_TIMEOUT_SECONDS = 20 * 60
RELEASE_POLL_SECONDS = 20
UPLOAD_TIMEOUT_SECONDS = 30 * 60

# Prefixes of the .env keys: <prefix>FTP_BASE, <prefix>FTP_USER, <prefix>SITE_URL
# and optionally <prefix>FTP_ADDRESS: the IP to connect to, when the name the server
# expects (login, certificate) points somewhere else in DNS
SITES = ("ELSE_", "GREYSOURCE_")


@dataclass(frozen=True)
class Site:
    ftp_base: str
    ftp_user: str
    url: str
    ftp_address: str | None

    @property
    def curl_address_options(self) -> list[str]:
        if not self.ftp_address:
            return []
        return ["--resolve", f"{urlsplit(self.ftp_base).hostname}:21:{self.ftp_address}"]


def read_env() -> dict[str, str]:
    env_file = ROOT / ".env"
    if not env_file.exists():
        raise SystemExit("Missing .env with FTP access (see .env.example)")
    lines = (line.strip() for line in env_file.read_text(encoding="utf-8-sig").splitlines())
    pairs = (line.split("=", 1) for line in lines if "=" in line and not line.startswith("#"))
    return {key.strip(): value.strip().strip("\"'") for key, value in pairs}


def load_sites() -> list[Site]:
    env = read_env()
    try:
        return [Site(env[f"{p}FTP_BASE"].rstrip("/") + "/", env[f"{p}FTP_USER"], env[f"{p}SITE_URL"].rstrip("/") + "/",
                     env.get(f"{p}FTP_ADDRESS")) for p in SITES]
    except KeyError as missing:
        raise SystemExit(f"Missing {missing} in .env (see .env.example)")


def wait_for_installer(version: str) -> dict:
    """GitHub Actions needs a few minutes to build the release after the tag is pushed."""
    deadline = time.monotonic() + RELEASE_TIMEOUT_SECONDS
    while True:
        try:
            with urllib.request.urlopen(RELEASE_API.format(version=version), timeout=30) as response:
                assets = json.load(response)["assets"]
            installer = next((a for a in assets if a["name"] == INSTALLER and a["state"] == "uploaded"), None)
            if installer:
                return installer
        except urllib.error.URLError as error:
            if getattr(error, "code", 404) != 404:
                print(f"GitHub: {error}, trying again")
        if time.monotonic() > deadline:
            raise SystemExit(f"Release v{version} is not ready, run publish_site.py when it is")
        print(f"Waiting for release v{version}...", flush=True)
        time.sleep(RELEASE_POLL_SECONDS)


def download_installer(version: str, folder: Path) -> Path:
    asset = wait_for_installer(version)
    target = folder / INSTALLER
    urllib.request.urlretrieve(asset["browser_download_url"], target)
    with target.open("rb") as file:
        digest = "sha256:" + hashlib.file_digest(file, "sha256").hexdigest()
    if digest != asset["digest"]:
        raise SystemExit(f"Downloaded {INSTALLER} is damaged: {digest}, expected {asset['digest']}")
    return target


def prepare_page(folder: Path) -> Path:
    """On our sites the button downloads the installer lying next to the page."""
    page = (ROOT / "index.html").read_text(encoding="utf-8")
    if GITHUB_INSTALLER_URL not in page:
        raise SystemExit("index.html has no installer link to replace")
    target = folder / "index.html"
    target.write_text(page.replace(GITHUB_INSTALLER_URL, INSTALLER), encoding="utf-8", newline="\n")
    return target


def upload(site: Site, file: Path) -> None:
    """Sends under a temporary name, so nobody downloads a half-uploaded file."""
    print(f"  -> {site.url}{file.name} ({file.stat().st_size / 1e6:.1f} MB)", flush=True)
    escaped_user = site.ftp_user.replace("\\", "\\\\").replace('"', '\\"')
    part = f"{file.name}.part"
    # The password goes through stdin, not through the command line visible to other processes
    subprocess.run(
        ["curl", "-K", "-", "-sS", "--ssl-reqd", "--ftp-create-dirs", "--max-time", str(UPLOAD_TIMEOUT_SECONDS),
         *site.curl_address_options, "-T", str(file), site.ftp_base + part,
         "-Q", f"-*DELE {file.name}", "-Q", f"-RNFR {part}", "-Q", f"-RNTO {file.name}"],
        input=f'user = "{escaped_user}"\n', text=True, encoding="utf-8", check=True, stdout=subprocess.DEVNULL)


def verify(site: Site, file: Path) -> None:
    request = urllib.request.Request(site.url + file.name, method="HEAD", headers={"Cache-Control": "no-cache"})
    with urllib.request.urlopen(request, timeout=60) as response:
        size = int(response.headers["Content-Length"])
    if size != file.stat().st_size:
        raise RuntimeError(f"{site.url}{file.name} has {size} bytes, expected {file.stat().st_size}")


def publish_to(site: Site, files: list[Path]) -> bool:
    print(site.url)
    try:
        for file in files:
            upload(site, file)
            verify(site, file)
        return True
    except (subprocess.CalledProcessError, urllib.error.URLError, RuntimeError) as error:
        print(f"  FAILED: {error}")
        return False


def publish(version: str, page_only: bool = False) -> bool:
    sites = load_sites()
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        # The installer goes first: the page must not link to a file that is not there yet
        files = [] if page_only else [download_installer(version, folder)]
        files.append(prepare_page(folder))
        return all([publish_to(site, files) for site in sites])


def main() -> int:
    parser = argparse.ArgumentParser(description="Publish the landing page and the installer")
    parser.add_argument("--page-only", action="store_true", help="send only index.html")
    args = parser.parse_args()
    version = (ROOT / "version.txt").read_text().strip()
    return 0 if publish(version, args.page_only) else 1


if __name__ == "__main__":
    sys.exit(main())
