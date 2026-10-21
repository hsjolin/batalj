FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Batalj.Proxy.Server/Batalj.Proxy.Server.csproj ./Batalj.Proxy.Server/
RUN dotnet restore ./Batalj.Proxy.Server/Batalj.Proxy.Server.csproj
COPY src/Batalj.Proxy.Server/ ./Batalj.Proxy.Server/
RUN dotnet publish ./Batalj.Proxy.Server/Batalj.Proxy.Server.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
# wireguard-tools: `wg genkey`/`wg pubkey` are used when provisioning app VPNs
RUN apk add --no-cache wireguard-tools
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "Batalj.Proxy.Server.dll"]
