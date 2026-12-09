# Build stage: compile and publish the worker
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/StepRunner.Worker -c Release -o /app

# Runtime stage: .NET runtime + Chromium
FROM mcr.microsoft.com/dotnet/runtime:11.0
WORKDIR /app
COPY --from=build /app .
RUN dotnet StepRunner.Worker.dll install-browsers
ENTRYPOINT ["dotnet", "StepRunner.Worker.dll"]