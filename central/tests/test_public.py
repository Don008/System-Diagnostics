"""Only synthetic rows. No network, enrollment or database."""
import sys, unittest, json, io, zipfile
from pathlib import Path
root=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(root/'central/server'))
from domain import classify, compare
from exports import workbook, pdf
import main
rows=json.loads((root/'demo/fleet.json').read_text())
class PublicTests(unittest.TestCase):
 def test_mapping(self):
  self.assertEqual(classify(['192.0.2.1'],{'192.0.2.0/24':'A','192.0.2.0/25':'B'}),'B')
  self.assertIsNone(classify([],{}))
 def test_missing_value(self):
  a,b=rows
  self.assertEqual(compare(dict(summary=a),dict(summary=b),dict(decisions=[]),dict(decisions=[]))['delta'],dict(coverage=45))
 def test_routes(self):
  self.assertTrue({'/api/fleet','/internal/computer','/api/invite'} <= {x.path for x in main.app.routes})
 def test_pdf(self):
  self.assertTrue(pdf(rows).startswith(b'%PDF'))
 def test_workbook(self):
  buf=io.BytesIO()
  workbook(rows,buf)
  with zipfile.ZipFile(buf) as z:
   self.assertIsNone(z.testzip())
   self.assertIn(b'All Machines',z.read('xl/workbook.xml'))
if __name__=='__main__':unittest.main()
