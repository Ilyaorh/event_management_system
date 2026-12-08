#!/bin/bash
# Резервная копия: ./scripts/backup.sh [файл]   Восстановление: pg_restore -c -d event_management файл
set -e
FILE="${1:-backup_$(date +%Y%m%d_%H%M%S).dump}"
docker exec event_management_db pg_dump -Fc -U postgres event_management > "$FILE"
echo "Готово: $FILE"
