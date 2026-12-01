"""Forward private test traffic with the same delay on both legs."""

import asyncio
import sys
from pathlib import Path


class Upstream(asyncio.DatagramProtocol):
    def __init__(self, relay, client):
        self.relay = relay
        self.client = client

    def datagram_received(self, data, _address):
        self.relay.loop.call_later(
            self.relay.delay, self.relay.transport.sendto, data, self.client
        )


class Relay(asyncio.DatagramProtocol):
    def __init__(self, host_port, delay):
        self.loop = asyncio.get_running_loop()
        self.host = ("127.0.0.1", host_port)
        self.delay = delay
        self.upstreams = {}

    def connection_made(self, transport):
        self.transport = transport

    def datagram_received(self, data, client):
        if client not in self.upstreams:
            self.upstreams[client] = self.loop.create_task(
                self.loop.create_datagram_endpoint(
                    lambda: Upstream(self, client),
                    remote_addr=self.host,
                    local_addr=("127.0.0.1", 0),
                )
            )
        self.upstreams[client].add_done_callback(
            lambda opened: self.loop.call_later(self.delay, opened.result()[0].sendto, data)
        )


async def main(host_port, delay_ms, ready_file):
    loop = asyncio.get_running_loop()
    transport, _ = await loop.create_datagram_endpoint(
        lambda: Relay(host_port, delay_ms / 1000), local_addr=("127.0.0.1", 0)
    )
    Path(ready_file).write_text(str(transport.get_extra_info("sockname")[1]), encoding="ascii")
    await asyncio.Future()


if __name__ == "__main__":
    # A Windows UDP receive can report an ICMP port-unreachable during a rebind.
    # The selector loop keeps the socket readable after that transient error.
    with asyncio.Runner(loop_factory=asyncio.SelectorEventLoop) as runner:
        runner.run(main(int(sys.argv[1]), int(sys.argv[2]), sys.argv[3]))
