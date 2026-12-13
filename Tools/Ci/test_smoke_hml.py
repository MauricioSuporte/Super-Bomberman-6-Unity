import tempfile
import unittest
from pathlib import Path
from urllib.error import HTTPError
from unittest.mock import Mock, call, patch

import smoke_hml


class HmlConnectionConfirmationTests(unittest.TestCase):
    def test_final_status_retries_one_timeout_and_still_requires_two_clients(self):
        route = "/rooms/test"
        processes = [Mock(**{"poll.return_value": None}) for _ in range(2)]
        for response, error in (
            ({"players": 2}, None),
            ({"players": 1}, RuntimeError),
            (TimeoutError(), TimeoutError),
        ):
            with self.subTest(response=response), patch.object(
                smoke_hml, "directory", side_effect=[TimeoutError(), response]
            ) as directory:
                if error is None:
                    smoke_hml.confirm_connections(route, processes)
                else:
                    with self.assertRaises(error):
                        smoke_hml.confirm_connections(route, processes)
                self.assertEqual([call(route), call(route)], directory.call_args_list)


class HmlRoomRetryTests(unittest.TestCase):
    def test_missing_room_restarts_full_check_once_with_isolated_output(self):
        def check(binary, output, deployment):
            if output.name != "retry":
                raise HTTPError(smoke_hml.DIRECTORY + "/rooms/test", 404, "gone", {}, None)
            (output / "result.json").write_text('{"clients":2}', encoding="utf-8")

        with tempfile.TemporaryDirectory() as root, patch.object(smoke_hml, "directory"), \
                patch.object(smoke_hml, "check_room", side_effect=check) as attempt:
            output = Path(root) / "test"
            smoke_hml.smoke("client.exe", output)
            self.assertEqual(attempt.call_count, 2)
            self.assertEqual((output / "result.json").read_text(encoding="utf-8-sig"), '{"clients":2}')

    def test_repeated_loss_or_other_errors_block_publication(self):
        for path, code, calls in [("/rooms/test", 404, 2), ("/rooms", 404, 1), ("/rooms/test", 403, 1)]:
            error = HTTPError(smoke_hml.DIRECTORY + path, code, "error", {}, None)
            with tempfile.TemporaryDirectory() as root, patch.object(smoke_hml, "directory"), \
                    patch.object(smoke_hml, "check_room", side_effect=error) as attempt:
                with self.assertRaises(HTTPError):
                    smoke_hml.smoke("client.exe", Path(root) / "test")
                self.assertEqual(attempt.call_count, calls)
