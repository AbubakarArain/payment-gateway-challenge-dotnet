# Build stage - compiles and publishes the API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/PaymentGateway.Api -c Release -o /app

# Runtime stage - smaller image used to actually run the app
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Expose API port inside container
EXPOSE 8080

# Start the application
ENTRYPOINT ["dotnet", "PaymentGateway.Api.dll"]