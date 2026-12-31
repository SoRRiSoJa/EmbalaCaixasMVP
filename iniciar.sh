#!/usr/bin/env bash
# Sobe o EmbalaCaixasMVP. Na primeira vez cria o .env com senhas sorteadas. Use --demo para carregar dados de exemplo.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"
command -v docker >/dev/null || { echo "Instale o Docker: https://docs.docker.com/engine/install/" >&2; exit 1; }
docker compose version >/dev/null 2>&1 || { echo "Falta o plugin Compose do Docker." >&2; exit 1; }
if [[ ! -f .env ]]; then
  # Um banco antigo não abre com uma senha nova: melhor parar do que sortear outra.
  if docker volume inspect embalacaixas_dados >/dev/null 2>&1; then
    echo "Já existe um banco do EmbalaCaixasMVP, mas falta o arquivo .env dele. Recupere o .env antes de continuar." >&2; exit 1
  fi
  sorteio() { head -c 64 /dev/urandom | od -An -tx1 | tr -d ' \n' | head -c "$1"; }
  demo=false; [[ "${1:-}" == "--demo" ]] && demo=true
  (umask 077; sed -e "s/^DB_SENHA=.*/DB_SENHA=$(sorteio 32)/" -e "s/^JWT_CHAVE=.*/JWT_CHAVE=$(sorteio 64)/" \
    -e "s/^ADMIN_SENHA=.*/ADMIN_SENHA=$(sorteio 12)/" -e "s/^DEMO=.*/DEMO=$demo/" .env.example > .env)
  echo "Arquivo .env criado."
fi
docker compose up -d --build --wait
valor() { sed -n "s/^$1=//p" .env; }
echo
echo "Pronto: http://localhost:$(valor WEB_PORTA)"
echo "Usuário: admin   Senha inicial: $(valor ADMIN_SENHA)"
