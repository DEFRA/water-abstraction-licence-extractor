import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route } from 'react-router-dom';
import {EnvironmentHeader} from "./components/EnvironmentHeader.tsx";
import LoadingSpinner from "./components/LoadingSpinner";

const ProcessRunsPage = lazy(() => import("./pages/ProcessRunsPage"));
const ListPage = lazy(() => import("./pages/ListPage"));
const ListSearchPage = lazy(() => import("./pages/ListSearchPage"));
const LicencesPage = lazy(() => import("./pages/LicencesPage"));
const ProcessRunErrorsPage = lazy(() => import("./pages/ProcessRunErrorsPage.tsx"));
const InspectionReportPage = lazy(() => import("./pages/InspectionReportPage"));
const InspectionReportVerificationPage = lazy(() => import("./pages/InspectionReportVerificationPage"));

function App() {
    return (
        <BrowserRouter>
            <EnvironmentHeader/>
            <Suspense fallback={<LoadingSpinner text="Loading..."/>}>
                <Routes>
                    <Route path="/" element={<ProcessRunsPage />} />
                    <Route path="/list" element={<ListPage />} />
                    <Route path="/listSearch" element={<ListSearchPage />} />
                    <Route path="/licences" element={<LicencesPage />} />
                    <Route path="/errors" element={<ProcessRunErrorsPage />} />
                    <Route path="/inspectionReport" element={<InspectionReportPage />} />
                    <Route path="/inspectionReportVerification" element={<InspectionReportVerificationPage />} />
                </Routes>
            </Suspense>
        </BrowserRouter>
    );
}

export default App
