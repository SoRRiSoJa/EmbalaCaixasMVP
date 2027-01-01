#!/usr/bin/env bash
# Cifra o acesso ao sistema pela rede da fábrica, com um certificado criado neste computador.
# Uso: ./https.sh NOME-OU-IP   O endereço que os outros aparelhos usam. Exemplo: ./https.sh 192.168.0.10
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"
[[ -f .env ]] || { echo "Rode ./iniciar.sh antes." >&2; exit 1; }
[[ $# -eq 1 && "$1" =~ ^[A-Za-z0-9.-]+$ ]] || { echo "Informe o nome ou o IP deste computador na rede. Exemplo: ./https.sh 192.168.0.10" >&2; exit 1; }
gravar() { if grep -q "^$1=" .env; then sed -i "s|^$1=.*|$1=$2|" .env; else echo "$1=$2" >> .env; fi; }
valor() { sed -n "s/^$1=//p" .env; }
perfis="$(valor COMPOSE_PROFILES)"
[[ ",$perfis," == *,https,* ]] || gravar COMPOSE_PROFILES "${perfis:+$perfis,}https"
gravar HTTPS true
gravar HTTPS_ENDERECO "$1"
# Sem isto, a porta sem cifra continuaria aberta para a rede.
gravar WEB_ENDERECO 127.0.0.1
docker compose up -d --build --wait
porta="$(valor HTTPS_PORTA)"
certificado=certificado-embalacaixas.crt
for _ in $(seq 20); do docker compose cp https:/data/caddy/pki/authorities/local/root.crt "$certificado" >/dev/null 2>&1 && break; sleep 1; done
[[ -f "$certificado" ]] || { echo "O certificado não foi criado. Veja: docker compose logs https" >&2; exit 1; }
echo
echo "Pronto: https://$1:${porta:-5443}"
echo "Instale $certificado em cada aparelho, como autoridade confiável. Sem isso, o navegador avisa que não conhece o certificado."
