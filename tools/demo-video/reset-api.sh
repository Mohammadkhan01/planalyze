#!/bin/bash
S=farmops-api
tmux -f /exec-daemon/tmux.portal.conf send-keys -t $S C-c
sleep 2
rm -f /tmp/demo-passkey.db*
tmux -f /exec-daemon/tmux.portal.conf send-keys -t $S "ASPNETCORE_ENVIRONMENT=Development RateLimiting__AuthPerMinute=1000 ConnectionStrings__Default='Data Source=/tmp/demo-passkey.db' dotnet run --no-launch-profile --urls http://localhost:5187" C-m
for i in $(seq 1 40); do sleep 1; curl -s localhost:5187/api/v1/auth/passkeys/status >/dev/null 2>&1 && break; done
sleep 3
curl -s localhost:5187/api/v1/auth/passkeys/status; echo
