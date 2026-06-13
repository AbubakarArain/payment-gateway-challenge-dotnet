# Instructions for candidates

This is the .NET version of the Payment Gateway challenge. If you haven't already read this [README.md](https://github.com/cko-recruitment/) on the details of this exercise, please do so now.

## Template structure
```
src/
    PaymentGateway.Api - ASP.NET Core Web API
test/
    PaymentGateway.Api.Tests - xUnit test project
imposters/ - bank simulator configuration (unchanged)

.editorconfig - unchanged
docker-compose.yml - runs the bank simulator and the API together
Dockerfile - builds the API image
PaymentGateway.sln
```

---
## Quick test

curl -X POST http://localhost:5000/api/payments ...

## Running the solution

Start the bank simulator:
```bash
docker compose up
```
run the API:
```bash
dotnet run --project src/PaymentGateway.Api 
```

Swagger URL http://localhost:5000/swagger

Example Requests
    Valid Payment
    {
        "cardNumber": "2222405343248877",
        "expiryMonth": 4,
        "expiryYear": 2030,
        "currency": "GBP",
        "amount": 100,
        "cvv": "123"
    }
    Expired Card
    {
        "cardNumber": "2222405343248877",
        "expiryMonth": 1,
        "expiryYear": 2020,
        "currency": "GBP",
        "amount": 100,
        "cvv": "123"
    }


### Running the tests

```bash
dotnet test
```

Tests use a mocked bank client, so Docker isn't needed for these.

---
## Payment flow

```
POST /api/payments
        │
   Validation --- fails --- Rejected (400, bank never called)
        │
        │ passes
   Call bank  --- authorized -- Authorized (200)
              --- declined    -- Declined  (200)
              --- unreachable -- Declined  (200)

GET /api/payments/{id}
        │
   Repository --- found     -- 200
              --- not found -- 404
```

---

## Design decisions

- Added Service layer so the controller calls `PaymentService`, not the repository directly
- Inline validation, not FluentValidation — the six validation rules are all in `PaymentService.ValidateRequest` however in production I would use FluentValidation
- Rejected payments aren't stored** — validation failed before anything was sent to the bank, so there's nothing to retrieve. Only Authorized and Declined payments go into the repository.
- Bank unavailable = Declined, not 500 — if the bank returns an error (e.g. 503) or the request fails, `BankClient` returns null, and `PaymentService` treats that the same as the bank saying no. From the merchant's side the payment didn't go through either way, and a 500 would make it look like our API is broken rather than the bank.
- CardNumberLastFour and CVV changed to a string to keep leading zeros, e.g. a card ending `0042` returns `"0042"` not `"42"`.
- Separate request/response models— `PostPaymentResponse` and `GetPaymentResponse` have the same fields right now but kept separate, since a GET would probably end up different from a POST in a real system.

---

## Assumptions

- A card expiring `06/2030` is valid through the end of June, not just the 1st.
- Currency is case-insensitive — `"gbp"` works the same as `"GBP"`.
- Only `USD`, `EUR`, and `GBP` are accepted, per the spec.

---

## What I'd change in production

- FluentValidation if the rules grew or needed reusing across endpoints.
- Currencies from config or enum instead of a hash or list.
- Authentication — there's none right now, which obviously wouldn't be okay for a real payment gateway.
- Ddd middleware for a consistent error response.
- Use automapper instead of manual mapping