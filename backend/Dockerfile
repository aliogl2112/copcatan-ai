# syntax=docker/dockerfile:1
# çöpçatan.ai API imajı (ADR-011). Bağlam: backend/ + adlandırılmış bağlam prompts/ (ADR-018).
# Derleme (repo kökünden): docker build --build-context prompts=prompts -t copcatan-api backend
# İmajlar etiket + digest ile sabit; Dependabot (docker) günceller.

FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ src/
RUN dotnet restore src/Api/Copcatan.Api.csproj --locked-mode
RUN dotnet publish src/Api/Copcatan.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# Chiseled-extra: kabuk ve paket yöneticisi yok, root olmayan kullanıcı; ICU + tzdata var
# (SqlClient invariant globalization modunu desteklemez).
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled-extra@sha256:c8dd08a50d8ffd19bd8da72edee05a7ac15b486a5b1869cf46fdb370bf1fbc76 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
# Sürümlü prompt paketi salt okunur dosya olarak; uygulama açılışta yükleyip doğrular.
COPY --from=prompts . ./prompts
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=1
EXPOSE 8080
USER $APP_UID
# Migration işi için: docker run ... copcatan-api migrate (ADR-009)
ENTRYPOINT ["dotnet", "Copcatan.Api.dll"]
