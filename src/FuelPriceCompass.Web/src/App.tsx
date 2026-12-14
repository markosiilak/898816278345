import { Center, Loader } from '@mantine/core';
import { Suspense, lazy } from 'react';
import { Route, Routes } from 'react-router-dom';
import Layout from '@/components/Layout';
import HomePage from '@/pages/HomePage';
import { tokens } from '@/lib/theme';

// Route-level code splitting: the lazily loaded chunks get a centred loader while they download.
function RouteFallback() {
  return (
    <Center mih={tokens.size.routeFallback}>
      <Loader color="navy" />
    </Center>
  );
}

// The chart pages pull in Recharts (~200 kB gzipped), so they are loaded on demand.
const PricesPage = lazy(() => import('@/pages/PricesPage'));
const DemandPage = lazy(() => import('@/pages/DemandPage'));
const ElectricityPage = lazy(() => import('@/pages/ElectricityPage'));
const MlPage = lazy(() => import('@/pages/MlPage'));
const NotFoundPage = lazy(() => import('@/pages/NotFoundPage'));

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<HomePage />} />
        <Route
          path="prices"
          element={
            <Suspense fallback={<RouteFallback />}>
              <PricesPage />
            </Suspense>
          }
        />
        <Route
          path="demand"
          element={
            <Suspense fallback={<RouteFallback />}>
              <DemandPage />
            </Suspense>
          }
        />
        <Route
          path="electricity"
          element={
            <Suspense fallback={<RouteFallback />}>
              <ElectricityPage />
            </Suspense>
          }
        />
        <Route
          path="ml"
          element={
            <Suspense fallback={<RouteFallback />}>
              <MlPage />
            </Suspense>
          }
        />
        <Route
          path="*"
          element={
            <Suspense fallback={<RouteFallback />}>
              <NotFoundPage />
            </Suspense>
          }
        />
      </Route>
    </Routes>
  );
}
