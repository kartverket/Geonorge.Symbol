using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Web;
using System.Web.Mvc;
using Geonorge.AuthLib.Common;
using Geonorge.Symbol.Models;
using Geonorge.Symbol.Services;

namespace Geonorge.Symbol.Controllers
{
    [HandleError]
    public class SymbolFilesController : Controller
    {
        ISymbolService _symbolService;
        private readonly IAuthorizationService _authorizationService;

        private static readonly log4net.ILog Log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public SymbolFilesController(ISymbolService symbolService, IAuthorizationService authorizationService)
        {
            _symbolService = symbolService;
            _authorizationService = authorizationService;
        }

        // GET: SymbolFiles/Create
        public ActionResult Create(Guid systemid)
        {
            ViewBag.Size = new SelectList(CodeList.Size, "Key", "Value");
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value");
            SymbolFile symbolFile = new SymbolFile();
            symbolFile.Symbol = _symbolService.GetSymbol(systemid);

            return View(symbolFile);
        }

        // POST: SymbolFiles/Create
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult Create(SymbolFile symbolFile, HttpPostedFileBase[] uploadFiles, bool autogenererFraSvg = false)
        {
            ViewBag.Size = new SelectList(CodeList.Size, "Key", "Value", symbolFile.Size);
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value", symbolFile.Type);

            if (symbolFile?.Symbol == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            var symbol = _symbolService.GetSymbol(symbolFile.Symbol.SystemId);
            if (symbol == null)
                return HttpNotFound();

            if (!_authorizationService.HasAccess(symbol.Owner,
                    ClaimsPrincipal.Current.GetOrganizationName()))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Unauthorized);
            }

            if (uploadFiles == null || uploadFiles.All(f => f == null))
                ModelState.AddModelError("uploadFiles", "Velg minst én fil");

            if (ModelState.IsValid)
            {
                try
                {
                    if (autogenererFraSvg)
                    {
                        ImageService.GetValidatedExtension(uploadFiles[0]?.FileName, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".svg" });
                        _symbolService.AddSymbolFilesFromSvg(symbolFile, uploadFiles[0]);
                    }
                    else
                    {
                        ImageService.ValidateUploads(uploadFiles, ImageService.AllowedSymbolFileExtensions);
                        _symbolService.AddSymbolFiles(symbolFile, uploadFiles.Where(f => f != null).ToArray());
                    }

                    return RedirectToAction("Details", "Files", new { systemid = symbol.SystemId });
                }
                catch (FileException exf)
                {
                    ModelState.AddModelError("uploadFiles", exf.Message);
                }
            }

            symbolFile.Symbol = symbol;
            return View(symbolFile);
        }

        // GET: SymbolFiles/Edit/5
        public ActionResult Edit(Guid? systemid)
        {
            if (systemid == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }

            ViewBag.Size = new SelectList(CodeList.Size, "Key", "Value");
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value");

            List<SymbolFile> symbolFiles = _symbolService.GetSymbolVariant(systemid.Value);
            if (symbolFiles == null)
            {
                return HttpNotFound();
            }
            return View(symbolFiles);
        }

        // GET: SymbolFiles/EditFile/5
        public ActionResult EditFile(Guid? systemid)
        {
            if (systemid == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }

            SymbolFile symbolFile = _symbolService.GetSymbolFile(systemid.Value);
            if (symbolFile == null)
            {
                return HttpNotFound();
            }

            ViewBag.Sizes = new SelectList(CodeList.Size, "Key", "Value", symbolFile.Size);
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value", symbolFile.Type);

            return View(symbolFile);
        }

        // POST: SymbolFiles/Edit/5
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult Edit(SymbolFile symbolFile, HttpPostedFileBase[] uploadFile, string FileToRemove)
        {
            ViewBag.Size = new SelectList(CodeList.Size, "Key", "Value");
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value");

            if (symbolFile?.SymbolFileVariant == null)
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

            var variants = _symbolService.GetSymbolVariant(symbolFile.SymbolFileVariant.SystemId);
            if (variants == null || variants.Count == 0)
                return HttpNotFound();

            if (!_authorizationService.HasAccess(variants[0].Symbol.Owner,
                    ClaimsPrincipal.Current.GetOrganizationName()))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Unauthorized);
            }

            // Only files belonging to the variant the user has access to may be removed
            SymbolFile fileToRemove = null;
            if (!string.IsNullOrEmpty(FileToRemove))
            {
                Guid fileToRemoveId;
                if (!Guid.TryParse(FileToRemove, out fileToRemoveId))
                    return new HttpStatusCodeResult(HttpStatusCode.BadRequest);

                fileToRemove = variants.FirstOrDefault(v => v.SystemId == fileToRemoveId);
                if (fileToRemove == null)
                    return new HttpStatusCodeResult(HttpStatusCode.Unauthorized);
            }

            var hasUpload = uploadFile != null && uploadFile.Length > 0 && uploadFile[0] != null;
            if (hasUpload)
            {
                try
                {
                    ImageService.ValidateUploads(uploadFile, ImageService.AllowedSymbolFileExtensions);
                }
                catch (FileException exf)
                {
                    ModelState.AddModelError("uploadFile", exf.Message);
                    return View(variants);
                }
            }

            foreach (var variant in variants)
            {
                variant.SymbolFileVariant.Name = symbolFile.SymbolFileVariant.Name;
                _symbolService.UpdateSymbolFile(variant);
            }

            if (hasUpload)
            {
                var file = variants.FirstOrDefault();
                symbolFile.SymbolFileVariant = file.SymbolFileVariant;
                symbolFile.Symbol = file.Symbol;
                _symbolService.AddSymbolFiles(symbolFile, uploadFile.Where(f => f != null).ToArray());
            }

            if (fileToRemove != null)
            {
                _symbolService.RemoveSymbolFile(fileToRemove);
            }

            variants = _symbolService.GetSymbolVariant(symbolFile.SymbolFileVariant.SystemId);

            return View(variants);
        }

        // POST: SymbolFiles/EditFile/5
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult EditFile(SymbolFile symbolFile)
        {
            var originalSymbolFile = _symbolService.GetSymbolFile(symbolFile.SystemId);

            ViewBag.Sizes = new SelectList(CodeList.Size, "Key", "Value", originalSymbolFile.Size);
            ViewBag.SymbolGraphics = new SelectList(CodeList.SymbolGraphics, "Key", "Value", originalSymbolFile.Type);

            if (!_authorizationService.HasAccess(originalSymbolFile.Symbol.Owner,
                    ClaimsPrincipal.Current.GetOrganizationName()))
            {
                return new HttpStatusCodeResult(HttpStatusCode.Unauthorized);
            }
            if (ModelState.IsValid)
            {
                try
                {
                    if (symbolFile.FileName != originalSymbolFile.FileName)
                    {
                        _symbolService.RenameFile(originalSymbolFile, symbolFile.FileName);
                        originalSymbolFile.FileName = symbolFile.FileName;
                    }

                    originalSymbolFile.Color = symbolFile.Color;
                    originalSymbolFile.Size = symbolFile.Size;
                    originalSymbolFile.Type = symbolFile.Type;
                       
                    _symbolService.UpdateSymbolFile(originalSymbolFile);
                    return RedirectToAction("edit", "symbolfiles", new { systemid = originalSymbolFile.SymbolFileVariant.SystemId });
                }
                catch (FileException exf)
                {
                    Log.Error(exf);
                    ModelState.AddModelError("errorFile", exf.Message);
                }
                catch (Exception ex){
                    Log.Error(ex);
                    ModelState.AddModelError("error", "Det oppstod en feil");
                }
            }

            return View(originalSymbolFile);
        }

        // GET: SymbolFiles/Delete/5
        public ActionResult Delete(Guid? systemid)
        {
            if (systemid == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            var symbolFiles = _symbolService.GetSymbolVariant(systemid.Value);
            if (symbolFiles == null)
            {
                return HttpNotFound();
            }
            return View(symbolFiles);
        }

        // POST: SymbolFiles/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult DeleteConfirmed(Guid? systemid)
        {
            var variant = _symbolService.GetSymbolVariant(systemid.Value).FirstOrDefault().SymbolFileVariant;
            var symbolFiles = _symbolService.GetSymbolVariant(systemid.Value).ToList();
            var symbolId = symbolFiles[0].Symbol.SystemId;
            if (_authorizationService.HasAccess(symbolFiles[0].Symbol.Owner,
                    ClaimsPrincipal.Current.GetOrganizationName()))
            {
                foreach (var file in symbolFiles)
                {
                    _symbolService.RemoveSymbolFile(file);
                }

                _symbolService.RemoveSymbolFileVariant(variant);
            }
            else { return new HttpStatusCodeResult(HttpStatusCode.Unauthorized); }
            return RedirectToAction("Details", "Files", new { systemid = symbolId });
        }

        protected override void OnException(ExceptionContext filterContext)
        {
            Log.Error("Error", filterContext.Exception);
        }
    }
}
