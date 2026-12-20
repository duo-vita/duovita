# Ansible hardening — DuoVita Compose host

Status: production CANDIDATE. Not executed against any host; no production approval.

## Requirements

- Ansible >= 2.17 with `community.general` and `ansible.posix` collections.
- Ubuntu LTS target with a working SSH session kept open while applying.

## Collections

```bash
ansible-galaxy collection install community.general ansible.posix
```

## Dry run then apply (approved host only)

```bash
cp infra/ansible/inventory.ini.example infra/ansible/inventory.ini
# edit inventory.ini and infra/ansible/group_vars/all.yml
ansible-playbook -i infra/ansible/inventory.ini infra/ansible/playbook.yml --check --diff
ansible-playbook -i infra/ansible/inventory.ini infra/ansible/playbook.yml
```

## What it does

- SSH: disables root/password/keyboard-interactive auth, limits auth tries and forwarding,
  keeps the session alive; validates with `sshd -t` before restarting.
- Firewall: ufw default deny incoming, allow outgoing, SSH restricted to the approved CIDRs in
  `duovita_allowed_ssh_cidrs` (the play fails fast when the list is empty; SSH is never opened
  to the world), 80/tcp and 443/tcp public.
- Updates: unattended-upgrades for security origins, automatic reboot disabled.
- Docker: installs `docker.io` and `docker-compose-v2`, enables the daemon, adds the deploy user.
- Time: chrony and UTC.
- Kernel: rp_filter, syncookies, redirect/source-route restrictions, dmesg restriction.
- fail2ban: optional sshd jail (default on).

## Test

The play fails fast when `duovita_allowed_ssh_cidrs` is empty; SSH is never opened to the world.
Verify the guard before applying:

```bash
ansible-playbook -i infra/ansible/inventory.ini infra/ansible/playbook.yml --check --diff
```

Expected with the default empty list: the `Require approved SSH CIDRs` assertion fails. Set at
least one approved CIDR in `infra/ansible/group_vars/all.yml` or the inventory, then re-run the
check and apply only on an approved host.

## Safety

- SSH hardening can lock you out. Keep an open session, use `--check --diff` first, and verify
  `sshd -t` output before applying.
- Do not run against production without explicit human approval and a rollback path.
- This playbook does not provision DNS, TLS, backups or the provider; those are separate runbooks.
