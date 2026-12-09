# Build stage: compile and publish the worker
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/StepRunner.Worker -c Release -o /app

# Runtime stage: .NET runtime + Chromium
FROM mcr.microsoft.com/dotnet/runtime:11.0
WORKDIR /app

# Playwright's bundled Node.js needs libatomic
RUN apt-get update \
    && apt-get install -y --no-install-recommends libatomic1 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app .
RUN dotnet StepRunner.Worker.dll install-browsers
ENTRYPOINT ["dotnet", "StepRunner.Worker.dll"]