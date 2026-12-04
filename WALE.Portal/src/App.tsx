import { BrowserRouter, Routes, Route } from 'react-router-dom';
import ProcessRunsPage from "./pages/ProcessRunsPage";
import ListPage from "./pages/ListPage";
import ListSearchPage from "./pages/ListSearchPage";
import LicencesPage from './pages/LicencesPage';
import ProcessRunErrorsPage from './pages/ProcessRunErrorsPage.tsx';
import InspectionReportPage from "./pages/InspectionReportPage";
import InspectionReportVerificationPage from "./pages/InspectionReportVerificationPage";
import {EnvironmentHeader} from "./components/EnvironmentHeader.tsx";

function App() {
    return (
        <BrowserRouter>
            <EnvironmentHeader/>
            <Routes>
                <Route path="/" element={<ProcessRunsPage />} />
                <Route path="/list" element={<ListPage />} />
                <Route path="/listSearch" element={<ListSearchPage />} />
                <Route path="/licences" element={<LicencesPage />} />
                <Route path="/errors" element={<ProcessRunErrorsPage />} />
                <Route path="/inspectionReport" element={<InspectionReportPage />} />
                <Route path="/inspectionReportVerification" element={<InspectionReportVerificationPage />} />
            </Routes>
        </BrowserRouter>
    );
}

export default App
