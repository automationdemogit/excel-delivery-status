# Delivery status report from an Excel order list

> **This is a portfolio demo.** It uses made-up orders and was not built for a real client.

*Order and reporting automation for online shops, built with Node.js, C# and APIs.*

## The problem

Many small shops keep their orders in Excel and check deliveries by pasting tracking codes into a carrier's website, one at a time. It is slow, and failed or returned parcels are noticed late.

## The solution

A C# command-line tool. Give it the order list and it:

1. checks every row and says which ones have mistakes;
2. looks up the delivery status of each tracking code through the [EasyPost](https://www.easypost.com) API;
3. writes a new Excel report. The original file is never changed.

```
orders.xlsx ──> check rows ──> look up statuses ──> report.xlsx
                                (EasyPost or mock)     ├ Summary
                                                       ├ All orders
                                                       └ Needs attention
```

## The result

For the 20 sample orders, the report shows at once that 5 need attention:

| Order | Status | What to do |
|---|---|---|
| #2006 | Return to sender | Parcel is coming back: contact the customer |
| #2010 | Failure | Delivery failed: contact the carrier or the customer |
| #2013 | Unknown | Carrier has no information: check the tracking code |
| #2017 | No tracking code | Add the tracking code |
| #2019 | Lookup failed | Check the tracking code: the carrier does not know it |

When something goes wrong:

| Situation | What happens |
|---|---|
| Tracking code is missing | Listed under "Needs attention" |
| Order ID appears twice, or a date is unreadable | Order is still looked up, the problem is shown in "All orders" |
| Long tracking code was saved as a number, so Excel dropped digits | Flagged instead of looking up a wrong code |
| Two orders share a tracking code | Looked up once |
| EasyPost is slow, down or limits requests | Tried 3 times, then marked "Lookup failed"; the other orders continue |
| The report file already exists | Nothing is overwritten |

## Try it in mock mode (no account needed)

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/DeliveryStatus -- samples/orders.xlsx
```

The report and a log are saved in the `output` folder. To choose the name, add it at the end: `... samples/orders.xlsx my-report.xlsx`.

Mock mode knows EasyPost's test codes `EZ1000000001` to `EZ7000000007`. Any other code counts as not found.

Run the automated tests with `dotnet test`.

## Install it on your own computer

You run this yourself. Your Excel files stay on your computer; in live mode, only tracking codes and carrier names are sent to EasyPost. The author has no access to your files or keys.

**1. Get the code.** You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/automationdemogit/excel-delivery-status.git
cd excel-delivery-status
dotnet run --project src/DeliveryStatus -- samples/orders.xlsx
```

Without Git, use **Code → Download ZIP** on GitHub instead.

**2. Run it on your file** (see the columns below):

```
dotnet run --project src/DeliveryStatus -- "C:\Shop\orders.xlsx"
```

**3. Optional: make a program for a Windows computer without .NET**

```
dotnet publish src/DeliveryStatus -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o output/app
```

Copy `output/app/DeliveryStatus.exe` to a folder on that computer, open a terminal in that folder and run `.\DeliveryStatus.exe orders.xlsx`. Settings are read from a `.env` file in the same folder, and reports go to its `output` folder.

**To update:** `git pull`. **To remove it:** delete the folder.

## Use your own file

Save it as `.xlsx`. The first sheet needs these column names in its first row, in any order: `Order ID`, `Customer`, `Order date`, `Carrier`, `Tracking code`. Dates are real Excel dates or text like `2026-12-28`. `Carrier` may be empty; EasyPost then tries to recognise it.

## Connect EasyPost

The EasyPost client is covered by automated tests, but has not been run with a real key yet.

1. Copy `.env.example` to `.env`.
2. Put your EasyPost **test** API key in `EASYPOST_API_KEY` and set `CARRIER_MODE=live`.
3. Run the same command again.

This demo refuses production keys, because production lookups cost money. In test mode only the test codes give meaningful answers, so **real parcels cannot be looked up with this version**. To use it in a shop, open a production account with EasyPost or your carrier, and have the key check in `Settings.cs` changed, or another carrier added as described below.

## Add another carrier

Everything carrier-specific is behind one interface, `ICarrierClient` in `src/DeliveryStatus/Carriers.cs`. A new carrier, such as GHN in Vietnam, needs one class that returns the same status words.

## Limits of this demo

- It shows the status at the moment it runs. It does not keep watching parcels.
- With a real carrier, a code EasyPost has never seen can be "unknown" at first and get its status later.
- Only the first sheet of the file is read.

## Code map

| File (in `src/DeliveryStatus`) | Purpose |
|---|---|
| `Orders.cs` | Reads the Excel file and checks rows |
| `Carriers.cs` | Carrier interface, mock and EasyPost |
| `Tracking.cs` | Looks up each code once; decides what needs attention |
| `ReportWriter.cs` | Writes the report |
| `Settings.cs`, `Cli.cs` | Settings and command line |

`samples/orders.xlsx` is made by `dotnet run scripts/make-sample.cs`.
