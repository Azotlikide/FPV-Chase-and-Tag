FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY Directory.Build.props ./
COPY src/FPVChaseAndTag.Signaling/FPVChaseAndTag.Signaling.csproj src/FPVChaseAndTag.Signaling/
RUN dotnet restore src/FPVChaseAndTag.Signaling/FPVChaseAndTag.Signaling.csproj
COPY src/FPVChaseAndTag.Signaling/ src/FPVChaseAndTag.Signaling/
RUN dotnet publish src/FPVChaseAndTag.Signaling/FPVChaseAndTag.Signaling.csproj \
    --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "FPVChaseAndTag.Signaling.dll"]
