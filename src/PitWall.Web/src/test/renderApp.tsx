import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { App } from "../App";
import { useUiStore } from "../state/uiStore";
import { usePreparationStore } from "../state/preparationStore";
import { useBaselineTransferStore, useTrackContextStore } from "../state/trackContext";

export function renderApp(initialRoute = "/") {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false, gcTime: Number.POSITIVE_INFINITY },
      mutations: { retry: false },
    },
  });
  useUiStore.setState({
    engineerCollapsed: false,
    engineerOpenOnMobile: false,
    trialBase: null,
  });
  usePreparationStore.setState({ setup: null, strategy: null });
  useTrackContextStore.setState({ game: null, trackName: null });
  useBaselineTransferStore.setState({ pending: null });
  const user = userEvent.setup();
  const view = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialRoute]}>
        <App />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { ...view, user, queryClient };
}
