import importlib.util
import pathlib
import unittest
spec = importlib.util.spec_from_file_location('package', pathlib.Path(__file__).resolve().parents[1]/'tools/package.py')
package = importlib.util.module_from_spec(spec)
spec.loader.exec_module(package)

class ManifestTests(unittest.TestCase):
    def test_preserve_history_and_other_plugins(self):
        unrelated = {'guid':'unrelated', 'versions':[]}
        old = {'guid':package.GUID, 'versions':[{'version':'1.2.0.0'}], 'imageUrl':'https://example.test/image'}
        new = {'version':'1.5.0.0','checksum':'new','sourceUrl':'https://example.test/PreShowPrompt.zip','targetAbi':'12.4.0.0'}
        result = package.merge_manifest([unrelated,old], {'guid':package.GUID}, new)
        self.assertEqual(result[0], unrelated)
        self.assertEqual([v['version'] for v in result[1]['versions']], ['1.5.0.0','1.2.0.0'])
        self.assertEqual(result[1]['imageUrl'],old['imageUrl'])
        self.assertEqual(len(package.merge_manifest(result, {'guid':package.GUID}, new)[1]['versions']),2)
        with self.assertRaises(ValueError):
            package.merge_manifest(result, {'guid':package.GUID}, dict(new, checksum='different'))
    def test_reject_malformed_or_duplicate_history(self):
        with self.assertRaises(ValueError):
            package.merge_manifest({}, {'guid':package.GUID}, {'version':'1.5.0.0'})
        old = {'guid':package.GUID,'versions':[]}
        with self.assertRaises(ValueError):
            package.merge_manifest([old,old], {'guid':package.GUID}, {'version':'1.5.0.0'})
