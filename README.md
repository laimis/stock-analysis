# Project for tracking stock and option buys and sells

The site allows to track stock and option purchases. Storage is managed using PostgreSQL.

Stock information and brokerage access are provided by the Schwab API (https://developer.schwab.com/). You will need your own Schwab developer app credentials when running the project. Set them with these environment variables:

- `SCHWAB_CALLBACK_URL`
- `SCHWAB_CLIENT_ID`
- `SCHWAB_CLIENT_SECRET`

If `SCHWAB_CALLBACK_URL` is not set, the app uses a dummy brokerage client.

# Current Build and Release status

![Build and test](https://github.com/laimis/stock-analysis/workflows/Build%20and%20test/badge.svg)

![Create Release](https://github.com/laimis/stock-analysis/workflows/Create%20Release/badge.svg)

# Implementation

## Frontend

Angular + ASP.NET Core. Nothing fancy, just basic screens to list your portfolio, search for stocks and provide their analysis.

## Backend

ASP.NET core, background tasks for stock price monitoring and 30 day sell reminders (avoid wash rule).

## Storage

Uses PostgreSQL for storing all information including event sourced aggregates.

## Deployments

Use Dockerfile to build a docker image that can then be run locally, on AWS, DigitalOcean, etc.

## Stock information

Stock information is provided by the Schwab API.
