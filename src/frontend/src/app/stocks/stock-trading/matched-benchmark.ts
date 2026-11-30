import type {PriceBar, StockPosition} from '../../services/stocks.service';

// what the money used in a position would have made in a benchmark
export interface MatchedBenchmark {
    // dollars put into the benchmark over the life of the position
    invested: number
    profit: number
    gainPct: number
}

// enough to cover weekends and market holidays
const MAX_DAYS_WITHOUT_PRICE = 7;

function addDays(date: string, days: number): string {
    const d = new Date(`${date}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + days);
    return d.toISOString().substring(0, 10);
}

// first date that has to be requested for priceOn to work from the start date
export function benchmarkPricesStart(start: string): string {
    return addDays(start, -MAX_DAYS_WITHOUT_PRICE);
}

// close on the date, or the last one before it if the market was closed, null if there is none.
// prices have to be in ascending order, dates are yyyy-mm-dd
export function priceOn(prices: PriceBar[], date: string): number | null {
    const earliestAllowed = addDays(date, -MAX_DAYS_WITHOUT_PRICE);
    for (let i = prices.length - 1; i >= 0; i--) {
        if (prices[i].dateStr <= date) {
            return prices[i].dateStr >= earliestAllowed ? prices[i].close : null;
        }
    }
    return null;
}

// Puts the same dollars in the benchmark on each date the position was opened or added to, and sells the same
// portion of it on each date the position was reduced. Benchmark is bought for short positions as well, as it
// represents the alternative use of the money. Null if the position is still open or a price is missing.
export function matchBenchmark(position: StockPosition, prices: PriceBar[]): MatchedBenchmark | null {
    if (!position.isClosed) {
        return null;
    }

    const isEntry = (type: string) => type === (position.isShort ? 'sell' : 'buy');
    const lastIndex = position.transactions.length - 1;

    let shares = 0;
    let units = 0;
    let invested = 0;
    let proceeds = 0;

    for (const [index, transaction] of position.transactions.entries()) {
        const price = priceOn(prices, transaction.date);
        if (price === null) {
            return null;
        }

        const quantity = Math.abs(transaction.numberOfShares);
        if (isEntry(transaction.type)) {
            const dollars = quantity * transaction.price;
            shares += quantity;
            units += dollars / price;
            invested += dollars;
        } else {
            // the last exit closes the position, do not leave rounding leftovers behind
            const portion = index === lastIndex || quantity >= shares ? 1 : quantity / shares;
            proceeds += units * portion * price;
            units -= units * portion;
            shares -= quantity;
        }
    }

    if (invested === 0) {
        return null;
    }

    const profit = proceeds - invested;
    return {invested, profit, gainPct: profit / invested};
}
