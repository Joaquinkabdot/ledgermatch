#!/usr/bin/env bash
# End-to-end demo against a running API (docker compose up): seeds the customers and invoices that the sample
# statements pay, imports the November CSV, reconciles, and prints the suggestions and the report.
# Requires curl and jq.
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:8080}"
API_KEY="${LEDGERMATCH_API_KEY:-local-development-key-not-a-secret}"
HERE="$(cd "$(dirname "$0")" && pwd)"

api() {
  local method="$1" path="$2"
  shift 2
  curl --silent --show-error --fail-with-body -X "$method" "$BASE_URL$path" -H "X-Api-Key: $API_KEY" "$@"
}

customer() {
  api POST /api/customers -H 'Content-Type: application/json' \
    -d "$(jq -n --arg name "$1" --arg iban "$2" '{name: $name, iban: (if $iban == "" then null else $iban end)}')" | jq -r .id
}

invoice() {
  api POST /api/invoices -H 'Content-Type: application/json' \
    -d "$(jq -n --arg n "$1" --arg c "$2" --arg i "$3" --arg d "$4" --argjson a "$5" \
      '{number: $n, customerId: $c, issueDate: $i, dueDate: $d, amount: $a}')" > /dev/null
  echo "  invoice $1 ($5 EUR)"
}

echo "Creating customers..."
pena=$(customer "Construcciones Peña S.L." "ES91 2100 0418 4502 0005 1332")
garcia=$(customer "Talleres Hermanos García, S.A." "ES60 0049 1500 0512 3456 7892")
levante=$(customer "Distribuciones Levante SL" "")
sonrisa=$(customer "Clínica Dental Sonrisa S.L.P." "ES10 0182 2370 4202 0123 4567")
martinez=$(customer "Panadería Artesana Martínez" "")

echo "Creating invoices..."
invoice 2026/0040 "$pena"     2026-10-01 2026-10-31 1210.00
invoice 2026/0041 "$pena"     2026-10-15 2026-11-14 605.00
invoice 2026/0042 "$garcia"   2026-10-05 2026-11-04 2420.00
invoice 2026/0043 "$garcia"   2026-10-20 2026-11-19 363.00
invoice 2026/0044 "$garcia"   2026-10-25 2026-11-24 484.00
invoice 2026/0045 "$levante"  2026-10-10 2026-11-09 726.00
invoice 2026/0046 "$sonrisa"  2026-10-12 2026-11-11 1815.00
invoice 2026/0047 "$martinez" 2026-10-18 2026-11-17 242.00
invoice 2026/0048 "$sonrisa"  2026-11-01 2026-12-01 999.99

echo "Importing the November statement..."
api POST /api/statements -F "file=@$HERE/statement-2026-11.csv" | jq .

echo "Running reconciliation..."
api POST /api/reconciliation/runs | jq .

echo "Suggestions waiting for a decision..."
api GET /api/matches/suggestions | jq '.items[] | {id, invoiceNumber, counterpartyName, amount, rule, confidence}'

echo "Report..."
api GET /api/reports/reconciliation | jq .
