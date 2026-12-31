# Imagem única para API e Web: docker build --build-arg PROJETO=EmbalaCaixasMVP.API .
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG PROJETO
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY EmbalaCaixasMVP.Domain/*.csproj EmbalaCaixasMVP.Domain/
COPY EmbalaCaixasMVP.Arrumacao/*.csproj EmbalaCaixasMVP.Arrumacao/
COPY EmbalaCaixasMVP.Roteirizacao/*.csproj EmbalaCaixasMVP.Roteirizacao/
COPY EmbalaCaixasMVP.Application/*.csproj EmbalaCaixasMVP.Application/
COPY EmbalaCaixasMVP.Infrastructure/*.csproj EmbalaCaixasMVP.Infrastructure/
COPY EmbalaCaixasMVP.API/*.csproj EmbalaCaixasMVP.API/
COPY EmbalaCaixasMVP.Web/*.csproj EmbalaCaixasMVP.Web/
RUN dotnet restore ${PROJETO}/${PROJETO}.csproj
COPY Sql/ Sql/
COPY EmbalaCaixasMVP.Domain/ EmbalaCaixasMVP.Domain/
COPY EmbalaCaixasMVP.Arrumacao/ EmbalaCaixasMVP.Arrumacao/
COPY EmbalaCaixasMVP.Roteirizacao/ EmbalaCaixasMVP.Roteirizacao/
COPY EmbalaCaixasMVP.Application/ EmbalaCaixasMVP.Application/
COPY EmbalaCaixasMVP.Infrastructure/ EmbalaCaixasMVP.Infrastructure/
COPY EmbalaCaixasMVP.API/ EmbalaCaixasMVP.API/
COPY EmbalaCaixasMVP.Web/ EmbalaCaixasMVP.Web/
RUN dotnet publish ${PROJETO}/${PROJETO}.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0
ARG PROJETO
ENV PROJETO=${PROJETO} ASPNETCORE_HTTP_PORTS=8080
WORKDIR /app
COPY --from=build /app .
# O volume das chaves de sessão do Web nasce com o dono certo.
RUN mkdir -p /chaves && chown $APP_UID /chaves
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet $PROJETO.dll"]
