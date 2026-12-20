#!/usr/bin/env bash
cd "$CLAUDE_PROJECT_DIR" || exit 0
echo "Live state (compare with HANDOFF.md before trusting it; migrations not checked):"
git log --oneline -5
echo "Ahead/behind origin/main (not fetched): $(git rev-list --left-right --count HEAD...origin/main 2>/dev/null || echo unchecked)"
echo "API /health: $(curl -s -m 20 -w ' HTTP %{http_code}' https://ca-pryvit-api.ambitiousbay-30fb9314.germanywestcentral.azurecontainerapps.io/health || echo ' unreachable')"
echo "Deployed images:"
timeout 20 az containerapp list -g rg-pryvit --query '[].[name, properties.template.containers[0].image]' -o tsv 2>/dev/null || echo "unchecked (az not logged in or timed out)"
