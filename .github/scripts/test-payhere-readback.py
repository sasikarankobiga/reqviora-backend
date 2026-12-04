"""Offline regression coverage for the read-only PayHere sandbox acceptance."""
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import patch
from decimal import Decimal

spec = importlib.util.spec_from_file_location("probe", Path(__file__).with_name("verify-provider-credentials.py"))
probe = importlib.util.module_from_spec(spec)
spec.loader.exec_module(probe)

class PayHereReadbackTests(unittest.TestCase):
    def receipt(self):
        return {"status": 1, "data": [{"payment_id": 123, "order_id": "fixture-1",
                 "status": "RECEIVED", "currency": "LKR", "amount": "50.00"}]}

    def test_matches_unique_received_fixture(self):
        probe.validate_sandbox_receipt(self.receipt(), "fixture-1", Decimal("50"), "LKR")

    def test_rejects_wrong_or_ambiguous_receipts(self):
        for field, value in (("payment_id", True), ("order_id", "other"),
                             ("status", "REFUNDED"), ("currency", "USD"),
                             ("amount", "50.01"), ("amount", "NaN")):
            with self.subTest(field=field, value=value):
                receipt = self.receipt()
                receipt["data"][0][field] = value
                with self.assertRaises(ValueError):
                    probe.validate_sandbox_receipt(receipt, "fixture-1", Decimal("50"), "LKR")
        receipt = self.receipt()
        receipt["data"].append(receipt["data"][0].copy())
        with self.assertRaises(ValueError):
            probe.validate_sandbox_receipt(receipt, "fixture-1", Decimal("50"), "LKR")

    def test_only_sandbox_oauth_and_read_only_get(self):
        env = {"PAYHERE_SANDBOX_APP_ID": "fixture-app",
               "PAYHERE_SANDBOX_APP_SECRET": "fixture-secret",
               "PAYHERE_SANDBOX_TEST_ORDER_ID": "fixture-1",
               "PAYHERE_SANDBOX_TEST_AMOUNT": "50.00",
               "PAYHERE_SANDBOX_TEST_CURRENCY": "LKR"}
        with patch.dict(probe.os.environ, env, clear=True), patch.object(
                probe, "request", side_effect=[
                    ({"access_token": "fixture-token", "scope": "SANDBOX"}, None),
                    (self.receipt(), None)]) as request:
            probe.payhere_readback()
        self.assertEqual(request.call_count, 2)
        self.assertEqual(request.call_args_list[0].args[0],
                         "https://sandbox.payhere.lk/merchant/v1/oauth/token")
        self.assertEqual(request.call_args_list[1].args[0],
                         "https://sandbox.payhere.lk/merchant/v1/payment/search?order_id=fixture-1")
        self.assertEqual(len(request.call_args_list[1].args), 2)
        self.assertEqual(request.call_args_list[1].kwargs, {})

    def test_non_sandbox_scope_stops_before_lookup(self):
        env = {"PAYHERE_SANDBOX_APP_ID": "fixture-app",
               "PAYHERE_SANDBOX_APP_SECRET": "fixture-secret",
               "PAYHERE_SANDBOX_TEST_ORDER_ID": "fixture-1",
               "PAYHERE_SANDBOX_TEST_AMOUNT": "50",
               "PAYHERE_SANDBOX_TEST_CURRENCY": "LKR"}
        with patch.dict(probe.os.environ, env, clear=True), patch.object(
                probe, "request", return_value=({"access_token": "fixture-token", "scope": "LIVE"}, None)) as request:
            with self.assertRaises(ValueError):
                probe.payhere_readback()
        request.assert_called_once()

if __name__ == "__main__":
    unittest.main()
