"""Exercise conflict/whitespace gates in isolated repositories, not user files."""
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

SOURCE = Path(__file__).resolve().parents[2] / 'scripts/check-code-quality.sh'


class CodeQualityTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory(prefix='hr-source-check-')
        self.addCleanup(self.folder.cleanup)
        self.root = Path(self.folder.name)
        (self.root / 'scripts').mkdir()
        shutil.copyfile(SOURCE, self.root / 'scripts/check-code-quality.sh')
        self.git('init', '-q', '-b', 'main')
        self.git('config', 'user.name', 'Synthetic Test')
        self.git('config', 'user.email', 'tests@example.invalid')

    def git(self, *args, check=True):
        return subprocess.run(['git', *args], cwd=self.root, text=True,
                              capture_output=True, check=check)

    def check_source(self):
        return subprocess.run(['bash', 'scripts/check-code-quality.sh'], cwd=self.root,
                              text=True, capture_output=True)

    def test_untracked_and_tracked_conflict_markers_are_rejected(self):
        for name in ['Example.cs', 'Example.razor', 'Example.sql']:
            for marker in ['<<<<<<< HEAD', '=======', '>>>>>>> origin/feature', '||||||| base']:
                with self.subTest(file=name, marker=marker):
                    path = self.root / name
                    path.write_text(marker + '\n')
                    result = self.check_source()
                    self.assertNotEqual(result.returncode, 0)
                    self.assertIn(name, result.stdout)
                    self.git('add', name)
                    self.assertNotEqual(self.check_source().returncode, 0)
                    self.git('rm', '-f', '--cached', name)
                    path.unlink()

    def test_marker_text_inside_a_string_is_not_a_conflict(self):
        (self.root / 'Example.cs').write_text('const string Marker = "<<<<<<< HEAD";\n')
        self.assertEqual(self.check_source().returncode, 0)

    def test_staged_and_unstaged_trailing_whitespace_are_rejected(self):
        path = self.root / 'Example.cs'
        path.write_text('class Example {}\n')
        self.git('add', '.')
        self.git('commit', '-qm', 'Synthetic baseline')
        path.write_text('class Example {}  \n')
        self.assertNotEqual(self.check_source().returncode, 0)
        self.git('add', 'Example.cs')
        self.assertNotEqual(self.check_source().returncode, 0)

    def test_unmerged_index_is_rejected_even_after_markers_are_removed(self):
        path = self.root / 'Example.cs'
        path.write_text('class Baseline {}\n')
        self.git('add', '.')
        self.git('commit', '-qm', 'Synthetic baseline')
        self.git('switch', '-qc', 'other')
        path.write_text('class Other {}\n')
        self.git('commit', '-qam', 'Other change')
        self.git('switch', '-q', 'main')
        path.write_text('class Main {}\n')
        self.git('commit', '-qam', 'Main change')
        self.assertNotEqual(self.git('merge', 'other', check=False).returncode, 0)
        path.write_text('class Resolved {}\n')
        result = self.check_source()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('Resolve these Git conflicts', result.stderr)
        self.git('add', 'Example.cs')
        self.assertEqual(self.check_source().returncode, 0)


if __name__ == '__main__':
    unittest.main()
