import { Component, OnInit, inject, ChangeDetectionStrategy } from '@angular/core';
import {ActivatedRoute} from '@angular/router';
import {
    StockPosition,
    PriceBar,
    PriceFrequency,
    StocksService,
    TradingStrategyPerformance} from '../../services/stocks.service';
import {GetErrors} from 'src/app/services/utils';
import {StockPositionsService} from "../../services/stockpositions.service";
import {catchError, map} from "rxjs/operators";
import {forkJoin, of, Subscription} from "rxjs";
import { FormsModule } from '@angular/forms';
import { ErrorDisplayComponent } from 'src/app/shared/error-display/error-display.component';
import { LoadingComponent } from 'src/app/shared/loading/loading.component';
import { CurrencyPipe, DatePipe, PercentPipe } from '@angular/common';
import { StockLinkAndTradingviewLinkComponent } from "src/app/shared/stocks/stock-link-and-tradingview-link.component";
import { StockTradingStrategiesComponent } from "src/app/shared/stocks/stock-trading-strategies.component";
import { ParsedDatePipe } from "../../services/parsedDate.filter";
import { StockSearchComponent } from "../stock-search/stock-search.component";

const DEFAULT_BENCHMARK_TICKERS = ["SPY", "QQQ", "ARKK", "IWM"];
const BENCHMARK_TICKERS_STORAGE_KEY = 'simulationBenchmarkTickers';
const SELECTIONS_STORAGE_KEY = 'simulationSelections';
const ACTUAL_TRADES_STRATEGY = 'Actual trades ⭐';

@Component({
    selector: 'app-stock-trading-simulations',
    templateUrl: './stock-trading-simulations.component.html',
    styleUrls: ['./stock-trading-simulations.component.css'],
    changeDetection: ChangeDetectionStrategy.Eager,
    imports: [
    FormsModule,
    ErrorDisplayComponent,
    LoadingComponent,
    PercentPipe, DatePipe, CurrencyPipe,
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
        this.stockPositions.simulatePositions(this.closePositions, this.numberOfTrades, this.strategy).subscribe(results => {
            this.results = results.sort((a, b) => b.performance.profit - a.performance.profit);
            this.loading = false;
            if (this.results.length > 0) {
                this.resetMissingStrategies();
                this.fetchBenchmarks();
            }
        }, error => {
            this.errors = GetErrors(error)
            this.loading = false;
        });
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
            this.alternateStrategy = '';
        }
    }
    
    getStrategyEntry(name:string) {
        return this.results.find(result => result.strategyName === name)
    }

    findTrade(position:StockPosition) {
        const alternateStrategy = this.getStrategyEntry(this.alternateStrategy);
        return alternateStrategy.results.find(r => r.position.ticker === position.ticker && r.position.opened === position.opened)
    }
    
    biggestWinnersComparedToActual() {
        const positions = this.getStrategyEntry(this.mainStrategy).results.slice();
        
        positions.sort((a, b) => {
                const bActualProfit = this.findTrade(b.position).position.profit;
                const aActualProfit = this.findTrade(a.position).position.profit;
                return (b.position.profit - bActualProfit) - (a.position.profit - aActualProfit)
            }
        );
        
        return positions;
    }

    fetchBenchmarks() {
        const earliest = this.results[0].performance.earliestDate;
        const latest = this.results[0].performance.latestDate;
        
        // take only date portion of the date
        const earliestDate = earliest.substring(0, earliest.indexOf('T'));
        const latestDate = latest.substring(0, latest.indexOf('T'));
        
        this.benchmarksSubscription?.unsubscribe();
        this.errors = [];

        if (this.benchmarkTickers.length === 0) {
            this.benchmarks = [];
            return;
        }

        const observables = this.benchmarkTickers.map(ticker =>
            this.stocks.getStockPricesForDates(ticker, PriceFrequency.Daily, earliestDate, latestDate).pipe(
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
        return this.stockPositions.simulatePositionsExportUrl(this.closePositions, this.numberOfTrades, this.strategy);
    }
}

