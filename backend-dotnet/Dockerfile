# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy project file and restore dependencies
COPY src/Batalj.Api/Batalj.Api.csproj ./Batalj.Api/
RUN dotnet restore ./Batalj.Api/Batalj.Api.csproj

# Copy source files and build
COPY src/Batalj.Api/ ./Batalj.Api/
RUN dotnet publish ./Batalj.Api/Batalj.Api.csproj -c Release -o /app/publish

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0

WORKDIR /app

# Install curl for healthcheck
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

# Copy published app
COPY --from=build /app/publish .

# Expose port
EXPOSE 3000

# Set environment variables
ENV ASPNETCORE_URLS=http://+:3000
ENV DOTNET_RUNNING_IN_CONTAINER=true

# Start the application
ENTRYPOINT ["dotnet", "Batalj.Api.dll"]
