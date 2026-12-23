# AI development environment reference

Fixed reference checked 2026-12-10 under the [AI Development Policy](AI_Model_Selection_Policy.md#owner-initiated-maintenance). Choose the environment first. A reference row does not authorize using the environment. **Project-validated** identifies a recorded Dungeon Lord use. **Documentation-supported** means official material supports the capability. **Experimental** means a preview or bounded evaluation candidate. **Unverified** applies to an unevidenced picker, account, permission, integration or project outcome. Trade names and reasoning levels are surface-specific.

## Local Codex and related execution surfaces

The existing [Codex matrix](AI_Model_Selection_Policy.md#21-current-approved-defaults) remains the fixed implementation matrix. It includes GPT-6 Luna Low for extremely mechanical work and Medium for Routine, GPT-6.2 Sol Medium for Standard and High for well-defined Complex, GPT-6.2 Astra Low for difficult independent review and Medium for unresolved high risk, then Astra High for Exceptional. Use the exact fallback order and conditions there. Work, Codex local/Desktop, Codex CLI, IDE, and Codex Cloud differ by selector, account and machine/tool access. Official documentation requires CLI 0.166.0 or later for GPT-6.2 Astra/Sol. They do not inherit a Work slider. Independently verify exact execution, especially cloud-to-local, build access and campaign reservations. Local Codex has recorded project implementation. GPT-6.2 Sol High is evidenced in this adoption. The #281 pilot supports the separate bounded worker guidance and limitations. Per-model/effort and Cloud/Work execution coverage remains unverified where there is no project record. No automatic environment switch. [Work and Codex](https://help.openai.com/en/articles/20001275-chatgpt-work-and-codex) · [AGENTS.md behavior](https://learn.chatgpt.com/docs/agent-configuration/agents-md) · [Codex subagents](https://learn.chatgpt.com/docs/agent-configuration/subagents) · [Configuration](https://learn.chatgpt.com/docs/config-file/config-reference).

## ChatGPT Chat and Work conversational review

| Task | Chat candidate | Work candidate | Same-surface fallback |
| --- | --- | --- | --- |
| Routine | GPT-6.2 Instant for mechanical or Thinking Medium for substantive checking | GPT-6 Luna Medium | A supported lighter setting for clearly bounded checking, then adequate Medium |
| Standard | GPT-6.2 Thinking Medium | GPT-6.2 Sol Medium | Adequate supported Thinking on Chat, GPT-6.1 Sol Medium on Work |
| Complex | GPT-6.2 Thinking High | GPT-6.2 Sol High | A sufficiently capable verified High setting on Chat, GPT-6.1 Sol High on Work |
| Ambiguous or High-Risk | GPT-6.2 Thinking High, Extra High when unresolved and available | GPT-6.2 Astra Low for difficult review, Medium for unresolved high risk | Sufficient higher Chat effort where justified or same-surface available Astra, then Sol only for bounded work |
| Exceptional | Justified Extra High or separately selectable GPT-6 Pro if appropriate | GPT-6.2 Astra High when available | Pause if no adequate configuration |

Review/planning use is established in the project, while exact picker and effort combinations need verification. Chat's Pro remains GPT-6 Pro, separately available by eligibility. ChatGPT Chat, Work and Codex are distinct surfaces. This table does not assign a Work or Codex selector name to ordinary Chat. Prefer direct repository/evidence inspection or approved exact exports. [Chat models and reasoning](https://help.openai.com/en/articles/20001354-gpt-6-and-other-models-in-chatgpt) · [Work and Codex settings](https://help.openai.com/en/articles/20001275-chatgpt-work-and-codex).

## Claude Code implementation and Claude Chat review

| Task | Claude Code candidate | Claude Chat candidate | Candidate fallback on selected surface |
| --- | --- | --- | --- |
| Routine | Haiku 5.5 Medium | Haiku 5.5 Medium | Sonnet 5.6 Low/Medium if offered |
| Standard | Sonnet 5.6 High | Sonnet 5.6 High | Opus 5.6 Medium if needed |
| Complex | Sonnet 5.6 High, with Opus 5.6 High if needed | Opus 5.6 Medium/High | Opus 5.6 High when adequate |
| Ambiguous or High-Risk | Opus 5.6 High | Opus 5.6 High | Fable 5.2 High if offered and justified |
| Exceptional | Fable 5.2 High or supported higher Opus 5.6 effort if adequate | Fable 5.2 High if supported and justified | Pause if no adequate configuration |

On 2026-12-21 the owner replaced Opus 5.5 and Sonnet 5.5 with the 5.6 versions in this table. That update changed only the names and did not recheck the rest of this reference. Model families and effort controls are documentation-supported. These project roles, account/worker selection and execution are unverified. The availability of `/effort`, configured subagents or Chat thinking does not establish the same picker or effective control in another client. A bounded Haiku Medium worker is a candidate only when explicit effective assignment, permissions and isolation can be verified. Otherwise use single-agent or read-only within policy. Claude Code documents loading `CLAUDE.md`. No project adapter is introduced without an authorized client and verified necessity. If later required, the smallest adapter references the repository entry point. [Anthropic model guidance](https://platform.claude.com/docs/en/about-claude/models/choosing-a-model) · [Claude effort settings](https://support.claude.com/en/articles/8664678-change-the-model-effort-and-thinking-settings) · [Project instructions](https://code.claude.com/docs/en/memory) · [Claude Code subagents](https://code.claude.com/docs/en/sub-agents).

## DeepSeek coding API candidates

| Task | Candidate, conditional on actual future client | Same-environment fallback |
| --- | --- | --- |
| Routine | `deepseek-flash`, low thinking or non-thinking for strictly mechanical work | Low-capable supported configuration or pause |
| Standard | `deepseek-flash`, high | Verified adequate Flash or Pro configuration |
| Complex | `deepseek-v4-pro`, high for text; Flash high/max candidate for image-dependent work | Sufficient verified profile with required inputs and tools |
| Ambiguous or High-Risk | `deepseek-v4-pro`, max for text and independently sufficient evidence | Pause if capability, verification or required modality is missing |
| Exceptional | Max only where justified and adequate | No automatic escalation |

Provider API documentation lists Flash as DeepSeek-V4.1-Flash-1017 (vision available) and Pro as DeepSeek-V4-Pro-0813 (text). API effort is low/high/max, with documented aliases such as medium and xhigh mapping to high. The owner has selected no coding client. Compatible interfaces are documentation-supported and preview functionality is experimental. Repository discovery, agent selection, effective controls, tests, safe local execution and Unity ownership remain unverified for project use. No substitute implementation path is approved. [API models](https://api-docs.deepseek.com/quick_start/pricing/) · [Thinking effort](https://api-docs.deepseek.com/guides/thinking_mode/) · [Documented integrations](https://api-docs.deepseek.com/quick_start/agent_integrations/codex/).

## DeepSeek Chat conversational candidates

| Task | Consumer Chat candidate | Same-surface fallback |
| --- | --- | --- |
| Routine | Ordinary chat for bounded reading | The available thinking mode if task requires it |
| Standard | Deep thinking if exposed | Adequate accessible review setting with exact evidence |
| Complex | Deep thinking plus sufficiently complete exact repo/evidence access | Pause affected review if either is unavailable |
| Ambiguous or High-Risk | Sufficient available thinking and independent evidence or pause | No automatic fallback to insufficient access |
| Exceptional | Verified capability and independent access required | No automatic fallback |

Unverified consumer picker, model identity, effort and repository/tool availability. API chatbot guidance is contextual and does not verify Chat access or API knobs in the consumer UI. Do not base merge approval on summaries. [Provider chatbot reference](https://api-docs.deepseek.com/guides/build_a_chatbot/).

## Evaluation boundary

Representative authorized project trials may measure accepted work, rework, review, context and usage, qualification time and owner intervention. Provider API prices and throughput do not establish project subscription usage or savings. No alternate provider use, subscription, credential, installation, external account/settings change or data transfer follows from this reference. Review inactive rows only when owner-requested under policy.
