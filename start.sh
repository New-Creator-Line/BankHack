#!/usr/bin/env bash
set -e

PROJECT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$PROJECT_DIR"

echo "🧠 Запуск BankHack AI Gateway (152-FZ Zero-PII-to-LLM) на http://localhost:8088..."
nohup dotnet run --project src/TeaMate.AiGateway.Api --urls http://localhost:8088 > "$PROJECT_DIR/.gateway.log" 2>&1 &
GATEWAY_PID=$!
echo "$GATEWAY_PID" > "$PROJECT_DIR/.gateway.pid"

for i in {1..20}; do
    if curl -s http://localhost:8088/health &> /dev/null; then
        echo "✅ BankHack AI Gateway запущен (PID: $GATEWAY_PID) -> http://localhost:8088/health"
        exit 0
    fi
    sleep 1
done

echo "⚠️ Gateway стартует, проверьте .gateway.log"
