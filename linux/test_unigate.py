import unittest
from unittest.mock import Mock

from unigate import Account, Session, remaining, tag


class GatewayTests(unittest.TestCase):
    def test_quota_units_and_missing_remaining(self):
        row = "Language.CycleDownloadedData<td>4000 MB</td><td>0</td><td>0</td><td>200</td>"
        self.assertEqual(remaining(row + "<td>1.5&nbsp;<label id='Language.GB'></label></td>"), 1536)
        self.assertEqual(remaining(row + "<td>N.A</td>"), 3800)

    def test_cdata(self):
        self.assertEqual(tag("<status><![CDATA[LIVE]]></status><message>ok</message>", "status"), "LIVE")

    def test_manual_selection_stays_active(self):
        manager = Session()
        first = Account("first", "")
        selected = Account("selected", "")
        manager.accounts = {first.user: first, selected.user: selected}
        first.left = 8000
        selected.left = 20
        first.session = Mock(return_value=True)
        selected.session = Mock(return_value=True)
        selected.refresh = Mock()
        manager.active = first
        manager.connect(selected)
        manager.check()
        first.session.assert_called_once_with(193)
        self.assertIs(manager.active, selected)
        self.assertTrue(manager.manual)

    def test_unconfirmed_logout_stops_switch(self):
        manager = Session()
        manager.active = Mock()
        manager.active.session.return_value = False
        selected = Mock()
        with self.assertRaises(ValueError):
            manager.connect(selected)
        selected.session.assert_not_called()
        self.assertIsNone(manager.active)


if __name__ == "__main__":
    unittest.main()
