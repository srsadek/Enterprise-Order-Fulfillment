FROM mcr.microsoft.com/dotnet/sdk:8.0 AS test
WORKDIR /src

COPY tests/OrderFulfillment.Specs/OrderFulfillment.Specs.csproj tests/OrderFulfillment.Specs/
RUN dotnet restore tests/OrderFulfillment.Specs/OrderFulfillment.Specs.csproj

COPY tests/OrderFulfillment.Specs/ tests/OrderFulfillment.Specs/
RUN dotnet build tests/OrderFulfillment.Specs/OrderFulfillment.Specs.csproj -c Release --no-restore

ENTRYPOINT ["dotnet", "test", "tests/OrderFulfillment.Specs/OrderFulfillment.Specs.csproj", "--no-build", "-c", "Release", "--filter", "Category=e2e", "--verbosity", "normal"]
