// llama.cpp 的 C 封装：只暴露几个「参数全是基本类型/指针」的函数，
// C# 侧就不用去匹配 llama_batch / llama_model_params 这些结构体布局。
//
// 2026-12-07 修：之前 qf_generate 每次只把「提示词最后一个 token」送进模型（prefill 缺失），
// 模型等于没看到问题，输出的是胡话。现在改成「整段 prefill → 逐 token 解码」，
// 并且每次生成前重建 KV（不重新加载模型），避免上一轮的上下文串味。
#include <stddef.h>
#include <stdlib.h>
#include <string.h>
#include <stdio.h>

#include "llama.h"

typedef void (*qf_piece_cb)(const char* piece, void* ud);

typedef struct qf_ctx {
    struct llama_model*   model;
    const struct llama_vocab* vocab;
    struct llama_context* lctx;
    struct llama_sampler* smpl;
    struct llama_context_params cp;
    int n_ctx;
    int used;          // 这一轮是否已经跑过（跑过就重建 KV）
} qf_ctx;

static void qf_log_cb(enum ggml_log_level level, const char* text, void* user_data) {
    (void)level; (void)text; (void)user_data;   // 手机端不刷日志
}

static struct llama_sampler* qf_make_sampler(void) {
    struct llama_sampler_chain_params sp = llama_sampler_chain_default_params();
    struct llama_sampler* smpl = llama_sampler_chain_init(sp);
    llama_sampler_chain_add(smpl, llama_sampler_init_top_k(40));
    llama_sampler_chain_add(smpl, llama_sampler_init_top_p(0.9f, 1));
    llama_sampler_chain_add(smpl, llama_sampler_init_temp(0.6f));   // 小模型别开太高，容易跑飞
    llama_sampler_chain_add(smpl, llama_sampler_init_dist(LLAMA_DEFAULT_SEED));
    return smpl;
}

void* qf_load(const char* path, int n_ctx, int n_threads) {
    llama_log_set(qf_log_cb, NULL);
    llama_backend_init();

    struct llama_model_params mp = llama_model_default_params();
    mp.n_gpu_layers = 99;          // 走 Metal（GPU）；没有 Metal 时 llama.cpp 会自动退回 CPU

    struct llama_model* model = llama_model_load_from_file(path, mp);
    if (!model) return NULL;

    struct llama_context_params cp = llama_context_default_params();
    cp.n_ctx = (uint32_t)(n_ctx > 0 ? n_ctx : 2048);
    cp.n_batch = 512;
    cp.n_threads = (uint32_t)(n_threads > 0 ? n_threads : 4);
    cp.n_threads_batch = cp.n_threads;

    struct llama_context* lctx = llama_init_from_model(model, cp);
    if (!lctx) { llama_model_free(model); return NULL; }

    qf_ctx* c = (qf_ctx*)calloc(1, sizeof(qf_ctx));
    c->model = model;
    c->vocab = llama_model_get_vocab(model);
    c->lctx = lctx;
    c->smpl = qf_make_sampler();
    c->cp = cp;
    c->n_ctx = cp.n_ctx;
    c->used = 0;
    return c;
}

// parse_special 必须是 1：ChatML 里的 <|im_start|>/<|im_end|> 要当作「特殊 token」切，
// 传 0 的话它们会被当普通文字拆碎，模型就不知道在对话，输出直接跑偏。
static int qf_tokenize(const struct llama_vocab* v, const char* text, llama_token* out, int cap) {
    return llama_tokenize(v, text, (int32_t)strlen(text), out, cap, 1, 1);
}

static void qf_reset(qf_ctx* c) {
    if (c->smpl) { llama_sampler_free(c->smpl); c->smpl = NULL; }
    if (c->lctx) { llama_free(c->lctx); c->lctx = NULL; }
    c->lctx = llama_init_from_model(c->model, c->cp);
    c->smpl = qf_make_sampler();
    c->used = 0;
}

int qf_generate(void* handle, const char* prompt, int max_tokens,
                char* out, int out_cap, qf_piece_cb cb, void* ud) {
    qf_ctx* c = (qf_ctx*)handle;
    if (!c || !prompt || !out) return -1;
    if (!c->lctx || !c->smpl) return -3;
    if (c->used) {
        qf_reset(c);
        if (!c->lctx || !c->smpl) return -3;
    }
    c->used = 1;
    out[0] = 0;

    llama_token* toks = (llama_token*)malloc(sizeof(llama_token) * (size_t)c->n_ctx);
    int n = qf_tokenize(c->vocab, prompt, toks, c->n_ctx - 8);
    if (n < 0) {
        // 负数是「需要多少个 token」：说明提示词太长。截短一半再试一次，别直接报「没有输出」
        int need = -n;
        if (need > c->n_ctx - 8) {
            size_t len = strlen(prompt);
            size_t keep = len / 2;
            char* cut = (char*)malloc(keep + 1);
            memcpy(cut, prompt + (len - keep), keep);
            cut[keep] = 0;
            n = qf_tokenize(c->vocab, cut, toks, c->n_ctx - 8);
            free(cut);
        }
    }
    if (n <= 0) { free(toks); return -2; }

    // 1) 整段 prefill：模型必须看到完整提示词。
    //    注意要按 n_batch 切块：一次塞超过 n_batch 的 token，llama_decode 会直接失败
    //    （提示词一长就「没有输出」，4B + 数据上下文时必踩）。
    int n_batch = (int)c->cp.n_batch;
    if (n_batch <= 0) n_batch = 512;
    for (int off = 0; off < n; off += n_batch) {
        int cnt = n - off;
        if (cnt > n_batch) cnt = n_batch;
        if (llama_decode(c->lctx, llama_batch_get_one(toks + off, cnt)) != 0) { free(toks); return -4; }
    }

    int written = 0;
    int produced = 0;
    if (max_tokens <= 0) max_tokens = 256;

    // 2) 逐 token 采样 + 单 token 解码
    for (int i = 0; i < max_tokens; i++) {
        if (n + 1 >= c->n_ctx) break;
        llama_token id = llama_sampler_sample(c->smpl, c->lctx, -1);
        llama_sampler_accept(c->smpl, id);
        if (llama_vocab_is_eog(c->vocab, id)) break;

        char piece[256];
        int np = llama_token_to_piece(c->vocab, id, piece, (int)sizeof(piece) - 1, 0, 1);
        if (np > 0) {
            piece[np] = 0;
            if (cb) cb(piece, ud);
            if (written + np < out_cap) {
                memcpy(out + written, piece, (size_t)np);
                written += np;
                out[written] = 0;
            }
        }
        toks[n++] = id;
        produced++;
        if (llama_decode(c->lctx, llama_batch_get_one(&toks[n - 1], 1)) != 0) break;
    }

    free(toks);
    return produced;
}

void qf_free(void* handle) {
    qf_ctx* c = (qf_ctx*)handle;
    if (!c) return;
    if (c->smpl) llama_sampler_free(c->smpl);
    if (c->lctx) llama_free(c->lctx);
    if (c->model) llama_model_free(c->model);
    free(c);
}

int qf_context_size(void* handle) {
    qf_ctx* c = (qf_ctx*)handle;
    return c ? c->n_ctx : 0;
}
