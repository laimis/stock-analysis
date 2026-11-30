import { Component, ElementRef, OnInit, ViewChild, inject, ChangeDetectionStrategy } from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {
    PriceBar,
    PriceFrequency,
    StocksService,
    TradingStrategyPerformance,
    TradingStrategyResult} from '../../services/stocks.service';
import {GetErrors} from 'src/app/services/utils';
import {StockPositionsService} from "../../services/stockpositions.service";
import {catchError, map} from "rxjs/operators";
import {forkJoin, of, Subscription} from "rxjs";
import { FormsModule } from '@angular/forms';
import { ErrorDisplayComponent } from 'src/app/shared/error-display/error-display.component';
import { LoadingComponent } from 'src/app/shared/loading/loading.component';
import { CurrencyPipe, DatePipe, DecimalPipe, PercentPipe } from '@angular/common';
import { StockLinkAndTradingviewLinkComponent } from "src/app/shared/stocks/stock-link-and-tradingview-link.component";
import { StockTradingStrategiesComponent } from "src/app/shared/stocks/stock-trading-strategies.component";
import { ParsedDatePipe } from "../../services/parsedDate.filter";
import { StockSearchComponent } from "../stock-search/stock-search.component";

const DEFAULT_BENCHMARK_TICKERS = ["SPY", "QQQ", "ARKK", "IWM"];
const BENCHMARK_TICKERS_STORAGE_KEY = 'simulationBenchmarkTickers';
const SELECTIONS_STORAGE_KEY = 'simulationSelections';
const ACTUAL_TRADES_STRATEGY = 'Actual trades ⭐';

interface SimulationSetup {
    numberOfTrades: number
    closePositions: boolean
    strategy: string
}

interface PerformanceSummary {
    kind: 'Actual' | 'Best simulated' | 'Benchmark'
    name: string
    returnPct: number
    profit: number
    capital: number
    // return difference from the actual trades
    diffPct: number
    detail?: string
}

interface TradeComparison {
    base: TradingStrategyResult
    alt: TradingStrategyResult
    profitDiff: number
    gainDiff: number
}

interface StrategyComparison {
    rows: TradeComparison[]
    baseProfit: number
    altProfit: number
    profitDiff: number
    better: number
    worse: number
    same: number
}

@Component({
    selector: 'app-stock-trading-simulations',
    templateUrl: './stock-trading-simulations.component.html',
    styleUrls: ['./stock-trading-simulations.component.css'],
    changeDetection: ChangeDetectionStrategy.Eager,
    imports: [
    FormsModule,
    ErrorDisplayComponent,
    LoadingComponent,
    PercentPipe, DatePipe, CurrencyPipe, DecimalPipe,
    StockLinkAndTradingviewLinkComponent,
    StockTradingStrategiesComponent,
    ParsedDatePipe,
    StockSearchComponent
]
})

export class StockTradingSimulationsComponent implements OnInit {
    private stockPositions = inject(StockPositionsService);
    private stocks = inject(StocksService);
    private route = inject(ActivatedRoute);

    results: TradingStrategyPerformance[];
    errors: string[];
    numberOfTrades: number = 40;
    closePositions: boolean = true;
    // strategy label trades must have to be simulated, empty for all
    strategy: string = '';
    availableStrategies: string[] = [];
    loading: boolean = false;
    benchmarkTickers: string[] = this.loadBenchmarkTickers();
    benchmarks: {ticker: string, prices: PriceBar[] }[] = [];
    private benchmarksSubscription: Subscription;

    readonly actualStrategyName = ACTUAL_TRADES_STRATEGY;
    // setup that produced the results on screen
    lastRun: SimulationSetup;
    // dates of the actual trades, yyyy-mm-dd
    period: { start: string, end: string };
    summaries: PerformanceSummary[] = [];
    comparison: StrategyComparison = null;

    @ViewChild('comparisonSection') comparisonSection: ElementRef<HTMLElement>;

    ngOnInit() {
        // query params take precedence over remembered selections
        this.loadSelections();

        this.route.queryParams.subscribe(queryParams => {
            const n = queryParams['n'];
            const closePositionsParam = queryParams['closePositions'];

            if (closePositionsParam) {
                this.closePositions = closePositionsParam === 'true';
            }

            if (n) {
                this.numberOfTrades = parseInt(n);
            }

            if (queryParams['strategy']) {
                this.strategy = queryParams['strategy'];
            }

        }, error => {
            this.errors = GetErrors(error);
        });

        this.loadAvailableStrategies();
    }

    private loadAvailableStrategies() {
        // keep the current selection visible until the full list arrives
        this.availableStrategies = this.strategy ? [this.strategy] : [];

        this.stockPositions.getPastTradingPerformance().subscribe(response => {
            // long term positions are never simulated
            this.availableStrategies = response.availableStrategies.filter(s => s !== 'longterm' && s !== 'longterminterest');
            if (!this.availableStrategies.includes(this.strategy)) {
                this.strategy = '';
            }
        }, error => {
            this.errors = GetErrors(error);
        });
    }

    simulateTrades() {
        this.loading = true
        this.errors = [];
        this.benchmarks = [];
        this.benchmarksSubscription?.unsubscribe();
        const setup = this.currentSetup();
        this.stockPositions.simulatePositions(setup.closePositions, setup.numberOfTrades, setup.strategy).subscribe(results => {
            this.results = results.sort((a, b) => b.performance.profit - a.performance.profit);
            this.lastRun = setup;
            this.loading = false;
            if (this.results.length > 0) {
                this.period = this.getPeriod();
                this.resetMissingStrategies();
                this.updateSummaries();
                this.updateComparison();
                this.fetchBenchmarks();
            }
        }, error => {
            this.errors = GetErrors(error)
            this.loading = false;
        });
    }
    
    private currentSetup(): SimulationSetup {
        return {
            numberOfTrades: this.numberOfTrades,
            closePositions: this.closePositions,
            strategy: this.strategy
        };
    }

    get setupChanged() {
        const current = this.currentSetup();
        return current.numberOfTrades !== this.lastRun.numberOfTrades ||
            current.closePositions !== this.lastRun.closePositions ||
            current.strategy !== this.lastRun.strategy;
    }

    addBenchmark(value: string) {
        const ticker = value?.trim().toUpperCase();
        if (!ticker || this.benchmarkTickers.includes(ticker)) {
            return;
        }

        this.updateBenchmarkTickers([...this.benchmarkTickers, ticker]);
    }

    removeBenchmark(ticker: string) {
        this.updateBenchmarkTickers(this.benchmarkTickers.filter(t => t !== ticker));
    }

    private updateBenchmarkTickers(tickers: string[]) {
        this.benchmarkTickers = tickers;
        localStorage.setItem(BENCHMARK_TICKERS_STORAGE_KEY, JSON.stringify(tickers));

        // results already on screen: refresh the comparison without rerunning the simulation
        if (this.results?.length > 0 && !this.loading) {
            this.fetchBenchmarks();
        }
    }

    private loadBenchmarkTickers(): string[] {
        try {
            const stored = JSON.parse(localStorage.getItem(BENCHMARK_TICKERS_STORAGE_KEY));
            if (Array.isArray(stored)) {
                return stored;
            }
        } catch {
            // unreadable value, use the defaults
        }
        return [...DEFAULT_BENCHMARK_TICKERS];
    }

    mainStrategy:string = ACTUAL_TRADES_STRATEGY;
    alternateStrategy:string = '';

    saveSelections() {
        sessionStorage.setItem(SELECTIONS_STORAGE_KEY, JSON.stringify({
            numberOfTrades: this.numberOfTrades,
            closePositions: this.closePositions,
            strategy: this.strategy,
            mainStrategy: this.mainStrategy,
            alternateStrategy: this.alternateStrategy
        }));
    }

    private loadSelections() {
        try {
            const stored = JSON.parse(sessionStorage.getItem(SELECTIONS_STORAGE_KEY));
            if (!stored) {
                return;
            }
            // the number input is null while empty, keep the default in that case
            this.numberOfTrades = stored.numberOfTrades ?? this.numberOfTrades;
            this.closePositions = stored.closePositions ?? this.closePositions;
            this.strategy = stored.strategy ?? this.strategy;
            this.mainStrategy = stored.mainStrategy ?? this.mainStrategy;
            this.alternateStrategy = stored.alternateStrategy ?? this.alternateStrategy;
        } catch {
            // unreadable value, use the defaults
        }
    }

    // a remembered strategy might not be part of the latest results
    private resetMissingStrategies() {
        if (!this.getStrategyEntry(this.mainStrategy)) {
            this.mainStrategy = ACTUAL_TRADES_STRATEGY;
        }
        if (!this.getStrategyEntry(this.alternateStrategy)) {
            // results are sorted by profit, default to the best one
            this.alternateStrategy = this.results.find(r => r.strategyName !== this.mainStrategy)?.strategyName ?? '';
        }
    }
    
    getStrategyEntry(name:string) {
        return this.results.find(result => result.strategyName === name)
    }

    private getActual() {
        return this.getStrategyEntry(ACTUAL_TRADES_STRATEGY) ?? this.results[0];
    }

    // each strategy exits on its own dates, use the actual trades for a period that does not depend on ranking
    private getPeriod() {
        const datePortion = (date: string) => date.substring(0, date.indexOf('T'));
        const {earliestDate, latestDate} = this.getActual().performance;
        return {start: datePortion(earliestDate), end: datePortion(latestDate)};
    }

    private updateSummaries() {
        const actual = this.getActual().performance;
        const best = this.results.find(r => r.strategyName !== ACTUAL_TRADES_STRATEGY);

        const summaries: PerformanceSummary[] = [{
            kind: 'Actual',
            name: 'Your trades',
            returnPct: actual.riskAdjustedReturn,
            profit: actual.profit,
            capital: actual.maxCashNeeded,
            diffPct: 0
        }];

        if (best) {
            summaries.push({
                kind: 'Best simulated',
                name: best.strategyName,
                returnPct: best.performance.riskAdjustedReturn,
                profit: best.performance.profit,
                capital: best.performance.maxCashNeeded,
                diffPct: best.performance.riskAdjustedReturn - actual.riskAdjustedReturn
            });
        }

        this.benchmarks.forEach(b => {
            const start = b.prices[0].close;
            const end = b.prices[b.prices.length - 1].close;
            const returnPct = (end - start) / start;
            summaries.push({
                kind: 'Benchmark',
                name: b.ticker,
                returnPct,
                profit: returnPct * actual.maxCashNeeded,
                capital: actual.maxCashNeeded,
                diffPct: returnPct - actual.riskAdjustedReturn,
                detail: `$${start.toFixed(2)} to $${end.toFixed(2)}`
            });
        });

        this.summaries = summaries;
    }

    compareStrategy(name: string) {
        this.mainStrategy = ACTUAL_TRADES_STRATEGY;
        this.alternateStrategy = name;
        this.comparisonChanged();
        this.comparisonSection?.nativeElement.scrollIntoView({behavior: 'smooth'});
    }

    comparisonChanged() {
        this.saveSelections();
        this.updateComparison();
    }

    private updateComparison() {
        const base = this.getStrategyEntry(this.mainStrategy);
        const alt = this.getStrategyEntry(this.alternateStrategy);
        if (!base || !alt) {
            this.comparison = null;
            return;
        }

        const rows = base.results
            .map(b => ({
                base: b,
                alt: alt.results.find(a => a.position.ticker === b.position.ticker && a.position.opened === b.position.opened)
            }))
            .filter(r => r.alt)
            .map(r => ({
                ...r,
                profitDiff: r.alt.position.profit - r.base.position.profit,
                // open positions have no realized gain to compare
                gainDiff: r.alt.position.gainPct == null || r.base.position.gainPct == null ?
                    null : r.alt.position.gainPct - r.base.position.gainPct
            }))
            .sort((a, b) => b.profitDiff - a.profitDiff);

        // differences below a cent are rounding
        const better = rows.filter(r => r.profitDiff >= 0.005).length;
        const worse = rows.filter(r => r.profitDiff <= -0.005).length;

        this.comparison = {
            rows,
            baseProfit: base.performance.profit,
            altProfit: alt.performance.profit,
            profitDiff: alt.performance.profit - base.performance.profit,
            better,
            worse,
            same: rows.length - better - worse
        };
    }

    fetchBenchmarks() {
        this.benchmarksSubscription?.unsubscribe();
        this.errors = [];

        if (this.benchmarkTickers.length === 0) {
            this.benchmarks = [];
            this.updateSummaries();
            return;
        }

        const observables = this.benchmarkTickers.map(ticker =>
            this.stocks.getStockPricesForDates(ticker, PriceFrequency.Daily, this.period.start, this.period.end).pipe(
                map(({prices}) => ({
                    ticker,
                    prices,
                    errors: prices.length === 0 ? ['no prices found'] : []
                })),
                // one bad ticker should not prevent the rest from showing
                catchError(error => of({ticker, prices: [] as PriceBar[], errors: GetErrors(error)}))
            )
        )

        this.benchmarksSubscription = forkJoin(observables).subscribe(fetched => {
            this.benchmarks = fetched.filter(b => b.prices.length > 0);
            this.updateSummaries();
            this.errors = fetched.flatMap(b => b.errors.map(e => `${b.ticker}: ${e}`));
        });
    }

    backgroundCssClassForActual(results: TradingStrategyPerformance[], strategyIndex: number, positionIndex: number) {
        const simulatedPosition = results[strategyIndex].results[positionIndex];
        const actualPosition = results[0].results[positionIndex];

        const simulatedProfit = simulatedPosition.position.profit;
        const actualProfit = actualPosition.position.profit;

        return actualProfit >= simulatedProfit ? 'bg-success' : '';
    }

    getExportUrl() {
        return this.stockPositions.simulatePositionsExportUrl(this.lastRun.closePositions, this.lastRun.numberOfTrades, this.lastRun.strategy);
    }
}

