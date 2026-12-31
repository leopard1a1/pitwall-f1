import { act, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { queryKeys } from "../api/queries";
import type { TrackCatalogDto } from "../api/contracts";
import { FakePitWallApi } from "./fakes";
import { renderApp } from "./renderApp";
import { useTrackContextStore } from "../state/trackContext";
import { makeSetupCatalog } from "./setupCatalogFixture";
import { makeTrackCatalog } from "./trackCatalogFixture";

function useF123(api: FakePitWallApi) {
  api.telemetry = { ...api.telemetry, game: "F1_23" };
}

async function findTrackSelect(): Promise<HTMLSelectElement> {
  await waitFor(() => expect(document.getElementById("tracks-page-track")).not.toBeNull());
  return document.getElementById("tracks-page-track") as HTMLSelectElement;
}

function withVerifiedDryBaseline(game: Parameters<typeof makeTrackCatalog>[0]): TrackCatalogDto {
  const catalog = makeTrackCatalog(game);
  const setup = makeSetupCatalog(game);
  const values = Object.fromEntries(
    setup.parameters.map((definition) => [
      definition.parameter,
      Number((definition.minimum + definition.step).toFixed(definition.decimals)),
    ]),
  );
  return {
    ...catalog,
    dryBaselineCount: 1,
    tracks: catalog.tracks.map((track, index) =>
      index === 0
        ? {
            ...track,
            dryBaseline: {
              weather: "Dry",
              name: "巴林干地基准",
              source: "测试核对来源",
              verificationNote: "已按 21 项目录核对",
              verifiedAt: "2026-12-31T00:00:00Z",
              values,
            },
          }
        : track,
    ),
  };
}

describe("G3 F1 23 赛道目录、共享选择与游戏隔离", () => {
  it("26 条主赛道可搜索，选中后顶栏、调教、计划与车库使用同一选择", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    useF123(api);
    const { user } = renderApp("/tracks");

    expect(await screen.findByText("F1 23 · 26 条")).toBeVisible();
    const select = await findTrackSelect();
    await waitFor(() => expect(within(select).getAllByRole("option")).toHaveLength(26));
    expect(select).toHaveValue("巴林国际赛道");
    expect(screen.getAllByText("附加").length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText(/赛道需求与特性/)).toBeVisible();
    expect(screen.getByText("模型值 · 非官方")).toBeVisible();
    expect(screen.getAllByText("未提供").length).toBeGreaterThan(0);
    expect(screen.getByText(/来源：公开资料 · 未做游戏内逐项核对/)).toBeVisible();
    expect(screen.getByRole("button", { name: "载入干地基准" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "载入湿地基准" })).toBeDisabled();
    expect(screen.getAllByText(/暂无经核对的干地基准/).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/暂无经核对的湿地基准/).length).toBeGreaterThan(0);

    const search = screen.getByLabelText("搜索赛道");
    for (const query of ["Silverstone", "英国大奖赛", "银石"]) {
      await user.clear(search);
      await user.type(search, query);
      const options = within(select).getAllByRole("option").filter((option) => !(option as HTMLOptionElement).disabled);
      expect(options).toHaveLength(1);
      expect(options[0]).toHaveTextContent("银石赛道");
    }
    await user.selectOptions(select, "银石赛道");
    const context = screen.getByLabelText("当前比赛上下文");
    expect(within(context).getByText("银石赛道")).toBeVisible();

    const mainNav = screen.getByRole("navigation", { name: "主导航" });
    await user.click(within(mainNav).getByRole("link", { name: "调教" }));
    expect(await screen.findByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await waitFor(() => expect(document.getElementById("setup-track")).not.toBeNull());
    const setupSelect = document.getElementById("setup-track") as HTMLSelectElement;
    await waitFor(() => expect(setupSelect).toHaveValue("银石赛道"));
    expect(await screen.findByText("当前赛道：银石赛道")).toBeVisible();

    await user.click(within(mainNav).getByRole("link", { name: "计划" }));
    expect(await screen.findByRole("heading", { level: 1, name: "比赛计划" })).toBeVisible();
    await waitFor(() => expect(document.getElementById("strategy-track")).not.toBeNull());
    expect(document.getElementById("strategy-track")).toHaveValue("银石赛道");

    await user.click(within(mainNav).getByRole("link", { name: "数据" }));
    await user.click(await screen.findByRole("link", { name: "记录与车库" }));
    await user.click(await screen.findByRole("link", { name: "车库" }));
    expect(await screen.findByRole("heading", { name: "调教库" })).toBeVisible();
    await waitFor(() => expect(document.getElementById("library-track")).toHaveValue("银石赛道"));
    expect(document.getElementById("strategy-library-track")).toHaveValue("银石赛道");
  });

  it("切换游戏会清空旧游戏不合容的赛道，其它游戏保留 6 条既有清单", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    useF123(api);
    const { user, queryClient } = renderApp("/tracks");
    const select = await findTrackSelect();
    await waitFor(() => expect(within(select).getAllByRole("option")).toHaveLength(26));
    const search = screen.getByLabelText("搜索赛道");
    await user.clear(search);
    await user.type(search, "Silverstone");
    await user.selectOptions(select, "银石赛道");

    act(() => {
      queryClient.setQueryData(queryKeys.telemetry, {
        ...api.telemetry,
        game: "F1_25",
        session: null,
      });
    });

    await waitFor(() => expect(useTrackContextStore.getState().trackName).toBeNull());
    await waitFor(() =>
      expect(
        within(document.getElementById("tracks-page-track") as HTMLSelectElement)
          .getAllByRole("option")
          .filter((option) => !(option as HTMLOptionElement).disabled),
      ).toHaveLength(6),
    );
    const nextSelect = document.getElementById("tracks-page-track") as HTMLSelectElement;
    await waitFor(() => expect(nextSelect).toHaveValue(""));
    expect(
      within(nextSelect).getAllByRole("option")
        .filter((option) => !(option as HTMLOptionElement).disabled)
        .map((option) => option.textContent),
    ).toEqual([
      "巴林国际赛道",
      "上海国际赛车场",
      "银石",
      "蒙扎",
      "新加坡滨海湾",
      "未收录测试赛道",
    ]);
    expect(screen.queryByRole("option", { name: "吉达滨海赛道" })).not.toBeInTheDocument();
    expect(screen.getByLabelText("当前比赛上下文")).not.toHaveTextContent("银石赛道");
    expect(screen.queryByRole("button", { name: "载入干地基准" })).not.toBeInTheDocument();
  });

  it("经核对基准需先确认带入字段，载入只填当前值且不自动保存", async () => {
    const api = new FakePitWallApi({ isHost: true, confirmed: true });
    useF123(api);
    api.trackCatalogBuilder = (game) => withVerifiedDryBaseline(game);
    const { user } = renderApp("/tracks");

    expect(await screen.findByText("F1 23 · 26 条")).toBeVisible();
    expect(await screen.findByRole("button", { name: "载入干地基准" }, { timeout: 3000 })).toBeEnabled();
    expect(screen.getByText(/当前可用：干地 1 条 · 湿地 0 条/)).toBeVisible();
    await user.click(screen.getByRole("button", { name: "载入干地基准" }));
    const preview = screen.getByRole("group", { name: "确认带入基准字段" });
    expect(within(preview).getByText(/巴林干地基准/)).toBeVisible();
    await waitFor(() => expect(within(preview).getAllByRole("listitem")).toHaveLength(21));
    expect(within(preview).getByText(/前翼气动设置：1/)).toBeVisible();
    await user.click(within(preview).getByRole("button", { name: "确认带入调教当前值" }));

    expect(await screen.findByRole("heading", { level: 1, name: "调教工作台" })).toBeVisible();
    await waitFor(() =>
      expect(screen.getByRole("slider", { name: "载油量 当前值" })).toHaveAttribute("aria-valuetext", "6 公斤"),
    );
    expect(screen.getByText(/已将干地基准“巴林干地基准”带入当前值/)).toBeVisible();
    expect(screen.getByText(/尚未保存为版本/)).toBeVisible();
    expect(api.requests.some((request) => request.method === "POST" && request.path === "/api/v1/setups")).toBe(false);
  });
});
