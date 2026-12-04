#!/usr/bin/python3
"""Read-only LAN discovery. Run separately with only CAP_NET_RAW, never from the web process."""
import ipaddress
import json
import os
import re
import subprocess
import time
from pathlib import Path

OUTPUT = Path('/var/lib/systemmonitor/arp-observations.json')
CIDR = os.environ.get('SM_LAN_CIDR', '')
INTERFACE = os.environ.get('SM_LAN_INTERFACE', '')


def collect():
    report = {'collected_at': int(time.time()), 'cidr': CIDR, 'replies': [], 'error': None}
    try:
        if not CIDR or not INTERFACE:
            raise ValueError('Set SM_LAN_CIDR and SM_LAN_INTERFACE')
        network = ipaddress.ip_network(CIDR)
        if network.version != 4 or network.num_addresses > 1024:
            raise ValueError('Use an IPv4 network of at most 1024 addresses')
        result = subprocess.run(['/usr/sbin/arp-scan', '--interface=' + INTERFACE,
                                 '--retry=3', '--timeout=500', '--interval=10', '--plain',
                                 '--numeric', '--quiet', CIDR],
                                capture_output=True, text=True, timeout=20, check=True)
        network = ipaddress.ip_network(CIDR)
        seen = set()
        for line in result.stdout.splitlines():
            fields = line.split()
            if len(fields) < 2 or not re.fullmatch(r'(?:[0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2}', fields[1]):
                continue
            address = ipaddress.ip_address(fields[0])
            if address not in network:
                continue
            seen.add((str(address), fields[1].lower()))
        # The scanner does not receive its own ARP replies. Include the real local interface
        # so a second claimant for the monitoring VM's address is also detected.
        interfaces = json.loads(subprocess.run(['/usr/sbin/ip', '-j', 'address', 'show', 'dev', INTERFACE],
                                              capture_output=True, text=True, timeout=3, check=True).stdout)
        for interface in interfaces:
            for address in interface.get('addr_info', []):
                if address.get('family') == 'inet' and ipaddress.ip_address(address['local']) in network:
                    seen.add((address['local'], interface['address'].lower()))
        report['replies'] = [{'ip': ip, 'mac': mac} for ip, mac in sorted(seen)]
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        report['error'] = 'ARP-опрос не выполнен: ' + type(error).__name__
    report['collected_at'] = int(time.time())
    temporary = OUTPUT.with_suffix('.tmp')
    with temporary.open('w', encoding='utf-8') as stream:
        json.dump(report, stream)
    os.chmod(temporary, 0o600)
    temporary.replace(OUTPUT)


if __name__ == '__main__':
    os.umask(0o077)
    collect()
