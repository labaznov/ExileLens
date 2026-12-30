from pathlib import Path
from unittest import TestCase
from zipfile import ZipFile
from hashlib import sha256
import re
import struct
import xml.etree.ElementTree as ET


class ReleaseTests(TestCase):
    """F1. Check the release inputs and the exact ZIPs offered to users."""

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

    def test_kay_pack(self):
        """F6 §2. Offline installation uses the unmodified Kay release credited in the docs."""
        pack = Path("data/kay/Kay-Filters.zip").read_bytes()
        self.assertEqual(sha256(pack).hexdigest(), "38e308522ec4eecd85f4ddf906198e392740b132ad57078ca74274324d6bd269")
        for document in ("README.md", "THIRD_PARTY_NOTICES.md"):
            self.assertIn("poe2-kay-filters/releases/tag/v2.1)", Path(document).read_text(encoding="utf-8"))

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
                                 "THIRD_PARTY_NOTICES.md", "data/catalog/catalog.json", "data/catalog/recognition-model.json"):
                    self.assertIn("ExileLens/" + required, files)
                self.assertEqual(archive.read("ExileLens/ExileLens.ico"), Path("assets/ExileLens.ico").read_bytes())
                self.assertEqual("ExileLens/coreclr.dll" in files, index == 0)
        self.assertEqual(sorted((folder / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines()), sorted(sums))
