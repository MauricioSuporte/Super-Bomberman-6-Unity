import unittest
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
