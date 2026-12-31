from pathlib import Path
from unittest import TestCase
from zipfile import ZipFile
from hashlib import sha256
import re
import struct
import xml.etree.ElementTree as ET


class ReleaseTests(TestCase):
    """F1. Check the release inputs and the exact ZIPs offered to users."""

    def test_trade_session(self):
        """F9 §2. Both download instructions and the multilingual guide explain sign-in."""
        text = Path("README.md").read_text(encoding="utf-8")
        guide = Path("data/guide/README.html").read_text(encoding="utf-8")
        for phrase in ("WebView2", "Sign in to Trade", "Sign out", "trade-requests.log", "5 ex"):
            self.assertIn(phrase, text)
        for label in ("Sign in to Trade", "Войти в Trade", "Bei Trade anmelden"):
            self.assertIn(label, guide)
        for stale in ("without a login or session cookie", "without an account or session",
                      "без учётной записи и игровой сессии", "ohne Konto oder Sitzung"):
            self.assertNotIn(stale, text + guide)

    def test_checker_release(self):
        """F6 §1. The release includes the live timer and current build verification instructions."""
        version = ET.parse("Directory.Build.props").findtext(".//Version")
        self.assertGreaterEqual(tuple(map(int, version.split("."))), (2, 2, 0))
        guide = Path("data/guide/README.html").read_text(encoding="utf-8")
        self.assertIn(f'<span id="version">{version}</span>', guide)
        self.assertGreaterEqual(guide.count("1–600"), 3)
        readme = Path("README.md").read_text(encoding="utf-8")
        self.assertIn("30 seconds", readme)
        self.assertIn("--repo labaznov/ExileLens --signer-workflow labaznov/ExileLens/.github/workflows/release.yml", readme)

    def test_sound_release(self):
        """F7 §1. The release identifies the subscription edition and its matching pack."""
        version = ET.parse("Directory.Build.props").findtext(".//Version")
        self.assertGreaterEqual(tuple(map(int, version.split("."))), (2, 3, 0))
        readme = Path("README.md").read_text(encoding="utf-8")
        self.assertIn(f"## New in {version}", readme)
        self.assertIn("Kay-Sounds.zip", readme)

    def test_kay_pack(self):
        """K2 §2. The embedded pack preserves every sound and path including the custom line."""
        path = Path("data/kay/Kay-Sounds.zip")
        self.assertTrue(path.is_file())
        self.assertEqual(sha256(path.read_bytes()).hexdigest(), "f4f10f3785a7533254056ca39a012a3159572f6c6ce0b008c074a19bc1008180")
        with ZipFile(path) as pack:
            self.assertEqual(len(pack.namelist()), 81)
            self.assertEqual(len({sha256(pack.read(i)).digest() for i in pack.infolist()}), 81)
            self.assertEqual(sum(i.file_size for i in pack.infolist()), 2287167)
            paths = sorted(pack.namelist())
            manifest = "".join(name + " " + sha256(pack.read(name)).hexdigest() + "\n" for name in paths)
            self.assertEqual(sha256(manifest.encode()).hexdigest(), "ed1e1a572ff3bcdc14e636fc4fd25a0d9148ea0cfe634725fe7157bdcc1fb035")
            self.assertIn("Kay/You have to corrupt this.mp3", paths)
            self.assertIn("Kay/Exalted Orb.mp3", paths)
            self.assertNotEqual(pack.read("Kay/Meh.mp3"), pack.read("Kay/Meh 2.mp3"))
            self.assertTrue(all(re.fullmatch(r"Kay/[^/]+\.mp3", n) for n in pack.namelist()))
        self.assertFalse(Path("data/kay/Kay-Filters.zip").exists())
        for document in ("README.md", "THIRD_PARTY_NOTICES.md"):
            self.assertIn("poe2-kay-filters/releases/tag/v2.1.3)", Path(document).read_text(encoding="utf-8"))

    def test_kay_subscriptions(self):
        """K2 §1–2, F10 §1–3. The manual and all three browser links describe subscription, not installation."""
        for document in ("README.md", "data/guide/README.html"):
            text = Path(document).read_text(encoding="utf-8")
            self.assertIn("Install Kay sounds", text)
            self.assertIn("81", text)
            self.assertNotIn("Kay-Filters.zip", text)
            for key in ("pdQR2XSQ", "4DoRmJhJ", "g3Y97yHE"):
                self.assertIn("https://pathofexile2.com/ru/item-filter/" + key, text)
        for language in ("", ".ru", ".de"):
            strings = ET.parse(f"src/Poe2Pricer.Core/Languages/Strings{language}.resx")
            for key in ("KaySubscribe", "KaySubscribeStrict", "KaySubscribeUberStrict", "KayUberStrict", "KayAccount", "KayIncomplete"):
                self.assertTrue(strings.findtext(f".//data[@name='{key}']/value"))

    def test_uber_strict_guide(self):
        """F10 §2–3. Both guides describe the versioned gem cutoff and shared sounds."""
        for document in ("README.md", "data/guide/README.html"):
            text = Path(document).read_text(encoding="utf-8")
            for phrase in ("Kay Endgame Uber Strict", "2.1.7", "Uncut Skill Gem", "Uncut Spirit Gem", "81"):
                with self.subTest(document=document, phrase=phrase):
                    self.assertIn(phrase, text)

    def test_version(self):
        """F3 §1. A local build identifies the stable Exile Lens version."""
        version = ET.parse("Directory.Build.props").findtext(".//Version")
        self.assertRegex(version, r"^(?:[2-9]|\d{2,})\.\d+\.\d+$")

    def test_client(self):
        """R23 §2. Both release documents name the verified game patch."""
        for document in ("README.md", "CHANGELOG.md"):
            with self.subTest(document=document):
                self.assertIn("Path of Exile 2 **1.0.1**", Path(document).read_text(encoding="utf-8"))

    def test_release_identity(self):
        """F4 §1. The Windows manifest and the documented download match this build."""
        version = ET.parse("Directory.Build.props").findtext(".//Version")
        self.assertGreaterEqual(tuple(map(int, version.split("."))), (2, 1, 0))
        identity = ET.parse("src/Poe2Pricer.App/app.manifest").find(".//{*}assemblyIdentity")
        self.assertEqual(identity.get("version"), version + ".0")
        self.assertIn(f"ExileLens-{version}-win-x64.zip", Path("README.md").read_text(encoding="utf-8"))
        self.assertIn(f"## {version} ", Path("CHANGELOG.md").read_text(encoding="utf-8"))

    def test_public_features(self):
        """F4 §2. Document the checker, manual updates and separate sound attribution."""
        readme = Path("README.md").read_text(encoding="utf-8")
        for text in ("12×12", "24×24", "15 minutes", "Ange", "Kay Endgame Strict", "Update from GitHub", "public account"):
            with self.subTest(text=text):
                self.assertIn(text, readme)
        notices = Path("THIRD_PARTY_NOTICES.md").read_text(encoding="utf-8")
        for text in ("poe2-kay-filters", "Kay Gaming", "Copyright (c) 2026 NeverSink"):
            with self.subTest(text=text):
                self.assertIn(text, notices)

    def test_identity(self):
        """F3 §1. Ship the new identity in every language and preserve the original profile."""
        document = (Path("data/guide") / "README.html").read_text(encoding="utf-8")
        self.assertIn("<title>Exile Lens", document)
        self.assertIn("ExileLens.exe", document)
        self.assertIn("Exile Lens", Path("README.md").read_text(encoding="utf-8"))
        self.assertIn("saxe78", Path("LICENSE").read_text(encoding="utf-8"))
        for language in ("", ".ru", ".de"):
            strings = Path(f"src/Poe2Pricer.Core/Languages/Strings{language}.resx")
            self.assertIn("Exile Lens", ET.parse(strings).findtext(".//data[@name='NoticeText']/value"))
        self.assertIn('LocalApplicationData), "poe2pricer"', Path("src/Poe2Pricer.Core/Settings.cs").read_text(encoding="utf-8"))
        self.assertIn('"poe2pricer.single-instance"', Path("src/Poe2Pricer.App/Program.cs").read_text(encoding="utf-8"))

    def test_mark(self):
        """F3 §2. Distinct tray and desktop sizes are embedded in the Exile Lens icon."""
        icon = Path("assets/ExileLens.ico")
        self.assertTrue(icon.exists())
        blob = icon.read_bytes()
        reserved, kind, count = struct.unpack_from("<HHH", blob)
        self.assertEqual((reserved, kind), (0, 1))
        sizes = set()
        for index in range(count):
            width, height, length, offset = struct.unpack_from("<BB6xII", blob, 6 + 16 * index)
            self.assertEqual(width, height)
            self.assertLessEqual(offset + length, len(blob))
            self.assertEqual(struct.unpack_from(">II", blob, offset + 16), (width or 256, height or 256))
            sizes.add(width or 256)
        self.assertTrue({16, 20, 24, 32, 48, 64, 128, 256}.issubset(sizes))
        self.assertEqual(ET.parse("src/Poe2Pricer.App/Poe2Pricer.App.csproj").findtext(".//ApplicationIcon"), "../../assets/ExileLens.ico")

    def test_standalone_workflow(self):
        """F5 §3. Scan and build only on the independent repository's main branch."""
        workflow = Path(".github/workflows/release.yml").read_text(encoding="utf-8")
        guard = "github.repository == 'labaznov/ExileLens' && github.ref == 'refs/heads/main'"
        self.assertEqual(re.findall(r"^    if: (github\.repository .*?)$", workflow, re.M), [guard, guard])

    def test_standalone_downloads(self):
        """F5 §2–3. New downloads keep the source of the original attestations visible."""
        readme = Path("README.md").read_text(encoding="utf-8")
        for text in ("https://github.com/labaznov/ExileLens/releases/latest",
                     "https://github.com/labaznov/ExileLens/actions/workflows/release.yml",
                     "--repo labaznov/poe2pricer --signer-workflow labaznov/poe2pricer/.github/workflows/release.yml"):
            with self.subTest(text=text):
                self.assertIn(text, readme)

    def test_standalone_guide(self):
        """F5 §3. The bundled guide links to the independent project."""
        self.assertIn('href="https://github.com/labaznov/ExileLens"', Path("data/guide/README.html").read_text(encoding="utf-8"))

    def test_security(self):
        """§3. Require the release checks and pinned actions."""
        workflow = Path(".github/workflows/release.yml").read_text(encoding="utf-8")
        for check in ("github/codeql-action/analyze@", "NuGetAuditMode=all", "clamscan",
                      "actions/attest@", "sha256sum --check", "--locked-mode"):
            self.assertIn(check, workflow, check)
        for action in re.findall(r"uses:\s*(\S+)", workflow):
            self.assertRegex(action, r"@[a-f0-9]{40}$")

    def test_downloads(self):
        """F3 §4. Verify names, data, runtime choice, hashes and distribution boundaries."""
        folder = Path("release")
        version = ET.parse("Directory.Build.props").findtext(".//Version")
        names = [f"ExileLens-{version}-win-x64{suffix}.zip" for suffix in ("", "-framework-dependent")]
        self.assertEqual(sorted(p.name for p in folder.iterdir()), sorted(names + ["SHA256SUMS.txt"]))
        sums = []
        for index, name in enumerate(names):
            path = folder / name
            with path.open("rb") as stream:
                digest = sha256()
                for block in iter(lambda: stream.read(1024 * 1024), b""):
                    digest.update(block)
            sums.append(f"{digest.hexdigest()}  {name}")
            with ZipFile(path) as archive:
                self.assertIsNone(archive.testzip())
                files = archive.namelist()
                self.assertEqual(len(files), len(set(p.lower() for p in files)))
                for member in files:
                    self.assertTrue(member.startswith("ExileLens/") and "\\" not in member and ":" not in member)
                    self.assertNotIn("..", member.split("/"))
                    self.assertNotRegex(member.lower(), r"/(\.git|\.local|diagnostics|tests|ninja|fixtures)/|/(settings\.json|log\.txt)$|\.(pdb|lnk)$")
                for required in ("ExileLens.exe", "ExileLens.dll", "ExileLens.ico", "Poe2Pricer.Core.dll", "LICENSE",
                                 "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll", "WebView2Loader.dll",
                                 "data/ui/stash-orbs-ornate.png",
                                 "THIRD_PARTY_NOTICES.md", "data/catalog/catalog.json", "data/catalog/recognition-model.json"):
                    self.assertIn("ExileLens/" + required, files)
                self.assertEqual(archive.read("ExileLens/ExileLens.ico"), Path("assets/ExileLens.ico").read_bytes())
                for data in ("data/ui/stash-orbs-ornate.png",):
                    self.assertEqual(archive.read("ExileLens/" + data), Path(data).read_bytes())
                self.assertFalse(any(re.search(r"(?i)(?:^|/)(?:trade-browser|checker-accounts\.json|checker-prices\.json|[^/]*\.log)(?:/|$)", f) for f in files))
                self.assertEqual("ExileLens/coreclr.dll" in files, index == 0)
        self.assertEqual(sorted((folder / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines()), sorted(sums))
