#!/usr/bin/env bash
# Prepara o mapa de ruas do OpenStreetMap e liga o serviço de rotas (OSRM) neste computador.
# Uso: ./mapa.sh REGIÃO [REGIÃO...]   Regiões: centro-oeste nordeste norte sudeste sul
# Perto de uma divisa, junte as regiões: ./mapa.sh sudeste sul. Rode de novo de tempos em tempos para atualizar as ruas.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"
[[ $# -gt 0 ]] || set -- sudeste
for regiao in "$@"; do
  case "$regiao" in centro-oeste|nordeste|norte|sudeste|sul) ;; *) echo "Região desconhecida: $regiao. Use centro-oeste, nordeste, norte, sudeste ou sul." >&2; exit 1 ;; esac
done
[[ -f .env ]] || { echo "Rode ./iniciar.sh antes." >&2; exit 1; }
imagem="$(docker compose --profile rotas config --images | grep osrm-backend)"
volume="$(docker compose --profile rotas config --format json | sed -n 's/.*"name": "\([^"]*_mapa\)".*/\1/p' | head -1)"

echo "1/3 Baixando o mapa de: $* (centenas de MB)."
# Cria o volume pelo Compose, para ele reconhecer como seu.
docker compose --profile rotas create rotas >/dev/null 2>&1
docker run --rm --user 0 -v "$volume:/dados" "$imagem" sh -c 'rm -rf /dados/baixado && mkdir /dados/baixado'
for regiao in "$@"; do
  docker run --rm --user 0 -v "$volume:/dados" curlimages/curl:8.17.0 -fL --retry 3 --progress-bar -o "/dados/baixado/$regiao.osm.pbf" "https://download.geofabrik.de/south-america/brazil/$regiao-latest.osm.pbf"
done

echo "2/3 Preparando as rotas. Pode demorar e usa vários GB de memória."
# Até 80% da memória livre: se faltar, só a preparação para, e nenhum outro programa é afetado.
memoria="$(awk '/MemAvailable/ { print int($2 * 0.8) }' /proc/meminfo)k"
if ! docker run --rm --user 0 --memory "$memoria" --memory-swap "$memoria" -v "$volume:/dados" "$imagem" bash -euo pipefail -c '
  rm -rf /dados/preparo; mkdir /dados/preparo; cd /dados/preparo
  apt-get update -qq; apt-get install -y -qq osmium-tool >/dev/null
  # Fica só rua de veículo, balsa e proibição de conversão. Casas, trilhas e entradas de garagem só gastariam memória.
  ruas=motorway,motorway_link,trunk,trunk_link,primary,primary_link,secondary,secondary_link,tertiary,tertiary_link,unclassified
  # Com mais de uma região, as ruas residenciais não cabem na memória de um computador comum. Medido entre cidades a 170 km: até 4 km e 5 minutos de diferença.
  [ "$(ls /dados/baixado | wc -l)" -gt 1 ] || ruas=$ruas,residential,living_street,road
  for f in /dados/baixado/*.osm.pbf; do osmium tags-filter --no-progress "$f" "w/highway=$ruas" w/route=ferry r/type=restriction -o "ruas-$(basename "$f")"; done
  osmium merge --no-progress ruas-*.osm.pbf -o mapa.osm.pbf
  rm -rf /dados/baixado ruas-*
  perfil=$(ls /opt/car.lua /usr/local/share/osrm/profiles/car.lua 2>/dev/null | head -1 || true)
  osrm-extract -t 4 -p "$perfil" mapa.osm.pbf
  osrm-partition -t 4 mapa.osrm
  osrm-customize -t 4 mapa.osrm
  rm mapa.osm.pbf'; then
  docker run --rm --user 0 -v "$volume:/dados" "$imagem" rm -rf /dados/preparo /dados/baixado
  echo "A preparação parou. O motivo mais comum é falta de memória: feche programas ou use menos regiões. Nada mudou no sistema em uso." >&2
  exit 1
fi
# Só troca o mapa em uso quando o novo ficou pronto.
docker compose --profile rotas stop rotas >/dev/null 2>&1 || true
docker run --rm -v "$volume:/dados" "$imagem" sh -ec 'rm -rf /dados/atual && mv /dados/preparo /dados/atual'

echo "3/3 Ligando o serviço."
gravar() { if grep -q "^$1=" .env; then sed -i "s|^$1=.*|$1=$2|" .env; else echo "$1=$2" >> .env; fi; }
perfis="$(sed -n 's/^COMPOSE_PROFILES=//p' .env)"
[[ ",$perfis," == *,rotas,* ]] || gravar COMPOSE_PROFILES "${perfis:+$perfis,}rotas"
gravar ROTAS_URL http://rotas:5000
docker compose up -d --wait
echo "Pronto. As próximas viagens usam as distâncias e os tempos pelas ruas."
