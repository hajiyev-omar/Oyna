import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useAddStaffMutation,
  useGetMyComplexesQuery,
} from "@/shared/api/staffApi";
import type { StaffRole } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatLocal, toLocalDigits } from "@/shared/lib/phone";
import { Field } from "@/shared/ui/field";
import { Panel } from "@/shared/ui/panel";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";

const roles = ["Scanner", "Manager"] as const;

export function StaffForm() {
  const { t } = useTranslation();
  const complexes = useGetMyComplexesQuery();
  const [add, adding] = useAddStaffMutation();

  const [name, setName] = useState("");
  const [digits, setDigits] = useState("");
  const [chosenId, setChosenId] = useState("");
  const [role, setRole] = useState<StaffRole>("Scanner");

  const complexId = chosenId || (complexes.data?.[0]?.id ?? "");

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const { error } = await add({
      name: name.trim(),
      phone: "+994" + digits,
      complexId,
      role,
    });
    if (error) return;
    setName("");
    setDigits("");
  }

  return (
    <Panel title={t("owner.staff.new")}>
      <form onSubmit={handleSubmit} className="mt-2 flex flex-col gap-3">
        <div className="grid items-end gap-4 sm:grid-cols-2 xl:grid-cols-[1fr_1.1fr_1.1fr_0.8fr_auto]">
          <Field
            label={t("owner.staff.name")}
            value={name}
            onChange={(e) => setName(e.target.value)}
            minLength={2}
            maxLength={50}
            required
          />
          <Field
            label={t("owner.staff.phone")}
            prefix="+994"
            type="tel"
            placeholder="00 000 00 00"
            value={formatLocal(digits)}
            onChange={(e) => setDigits(toLocalDigits(e.target.value))}
            pattern="\d{2} \d{3} \d{2} \d{2}"
            required
          />
          <Select
            label={t("owner.staff.complex")}
            value={complexId}
            onChange={(e) => setChosenId(e.target.value)}
            required
          >
            {complexes.data?.map((complex) => (
              <option key={complex.id} value={complex.id}>
                {complex.name}
              </option>
            ))}
          </Select>
          <Select
            label={t("owner.staff.role")}
            value={role}
            onChange={(e) => setRole(e.target.value as StaffRole)}
          >
            {roles.map((value) => (
              <option key={value} value={value}>
                {t(`owner.staff.roles.${value}`)}
              </option>
            ))}
          </Select>
          <div className="flex h-11 items-center">
            <SmallButton type="submit" disabled={adding.isLoading}>
              {t("owner.staff.add")}
            </SmallButton>
          </div>
        </div>
        <ErrorText error={adding.error ?? complexes.error} />
        <p className="text-[13px] text-text-secondary">
          {t("owner.staff.hint")}
        </p>
      </form>
    </Panel>
  );
}
