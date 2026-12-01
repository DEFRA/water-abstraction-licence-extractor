import {useEffect, useState} from 'react';
import {Link, useLocation, useSearchParams} from 'react-router-dom';
import {waleApiBaseUrl} from '../api/apiClient.ts';
import {getProcessRuns} from '../utils/dropDownUtils.tsx';
import {processNotificationService} from '../utils/processNotificationService.ts';
import {getEnvironmentColour, getEnvironmentName} from '../utils/environment.ts';

export function EnvironmentHeader() {
    const [searchParams] = useSearchParams();
    const location = useLocation();
    const [runLabel, setRunLabel] = useState<string | null>(null);
    const [isConnected, setIsConnected] = useState(processNotificationService.isConnected);

    const processRunId = Number(searchParams.get('processRunId')) || null;
    const environment = getEnvironmentName(waleApiBaseUrl);
    const colour = getEnvironmentColour(environment);

    useEffect(() => {
        if (!processRunId) {
            setRunLabel(null);
            return;
        }

        let cancelled = false;

        getProcessRuns()
            .then(runs => {
                if (cancelled) return;

                const run = runs.find(r => r.processRunId === processRunId);

                setRunLabel(run?.name && run?.description
                    ? `${run.name} (${run.description})`
                    : run?.name || run?.description || null);
            })
            .catch(error => {
                console.warn('Could not load the process run name', error);
                if (!cancelled) setRunLabel(null);
            });

        return () => {
            cancelled = true;
        };
    }, [processRunId]);

    useEffect(() => {
        let disposed = false;

        const setState = () => {
            if (!disposed) setIsConnected(processNotificationService.isConnected);
        };

        const unsubscribeReconnecting = processNotificationService.onReconnecting(setState);
        const unsubscribeReconnected = processNotificationService.onReconnected(setState);
        const unsubscribeClosed = processNotificationService.onClosed(setState);

        void processNotificationService.start().then(setState).catch(error => {
            console.error('SignalR connection error:', error);
            setState();
        });

        return () => {
            disposed = true;
            unsubscribeReconnecting();
            unsubscribeReconnected();
            unsubscribeClosed();
        };
    }, []);

    return (
        <div
            style={{
                background: colour,
                color: '#fff',
                padding: '10px 16px',
                display: 'flex',
                alignItems: 'baseline',
                gap: '18px',
                fontSize: '26px',
                lineHeight: 1.2,
                letterSpacing: '0.5px',
                position: 'sticky',
                top: 0,
                zIndex: 1000
            }}
        >
            <div style={{flex: 1, display: 'flex', alignItems: 'baseline', gap: '18px'}}>
                {location.pathname !== '/' && (
                    <Link
                        to="/"
                        title="Back to process runs"
                        style={{color: '#fff', textDecoration: 'none'}}
                    >
                        &#8617;
                    </Link>
                )}

                <span style={{fontWeight: 800}}>{environment}</span>
            </div>

            {processRunId && (
                <div
                    style={{
                        fontWeight: 600,
                        minWidth: 0,
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap'
                    }}
                >
                    Run {processRunId}{runLabel ? ` - ${runLabel}` : ''}
                </div>
            )}

            <div style={{flex: 1, textAlign: 'right', fontSize: '18px', opacity: 0.9}}>
                SignalR: {isConnected ? 'Connected' : 'Disconnected'}
            </div>
        </div>
    );
}
